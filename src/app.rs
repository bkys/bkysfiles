use crate::config::{self, Config};
use crate::fs;
use crate::model::{Entry, SortKey, Tab, ViewMode};
use crate::shell::{self, Drive, IconCache, KnownFolder};
use std::path::{Path, PathBuf};
use std::sync::atomic::{AtomicBool, Ordering};
use std::sync::{mpsc, Arc, Mutex};
use std::sync::mpsc::Receiver;
use std::time::{Duration, Instant};

pub enum Act {
    Navigate(PathBuf),
    Back,
    Forward,
    Up,
    Refresh,
    Open(usize),
    OpenNewTab(usize),
    OpenSelected,
    SelectOnly(usize),
    Click {
        idx: usize,
        ctrl: bool,
        shift: bool,
        double: bool,
    },
    SelectAll,
    OpenWith(usize),
    Copy,
    Cut,
    Paste,
    Delete {
        permanent: bool,
    },
    Rename,
    NewFolder,
    CopyPath,
    Properties,
    AddFavorite(PathBuf),
    RemoveFavorite(PathBuf),
    SetSort(SortKey),
    SetView(ViewMode),
    NewTab,
    CloseTab(usize),
    ActivateTab(usize),
    TogglePreview,
    ToggleDark,
    About,
    ClearFilter,
    FocusFilter,
    EditPath,
    StartSearch,
    ExitSearch,
}

pub struct SearchState {
    pub query: String,
    pub root: PathBuf,
    pub results: Arc<Mutex<Vec<Entry>>>,
    pub done: Arc<AtomicBool>,
    pub cancel: Arc<AtomicBool>,
    pub shown: usize,
    pub finished: bool,
}

pub struct Clipboard {
    pub paths: Vec<PathBuf>,
    pub cut: bool,
}

pub enum Dialog {
    Rename {
        path: PathBuf,
        name: String,
    },
    NewFolder {
        parent: PathBuf,
        name: String,
    },
    Delete {
        paths: Vec<PathBuf>,
        permanent: bool,
    },
}

#[derive(Default)]
pub struct PreviewState {
    pub key: Option<(PathBuf, u64)>,
    pub texture: Option<egui::TextureHandle>,
    pub image_size: Option<(u32, u32)>,
    pub text: Option<String>,
    pub error: Option<String>,
}

#[derive(Default)]
pub struct ThumbCache {
    map: std::collections::HashMap<PathBuf, (u64, egui::TextureHandle)>,
    pending: std::collections::HashSet<PathBuf>,
    failed: std::collections::HashSet<PathBuf>,
    rx: Option<Receiver<(PathBuf, u64, egui::ColorImage)>>,
    tx: Option<mpsc::Sender<(PathBuf, u64, egui::ColorImage)>>,
}

impl ThumbCache {
    pub fn poll(&mut self, ctx: &egui::Context) {
        let Some(rx) = &self.rx else {
            return;
        };
        loop {
            match rx.try_recv() {
                Ok((path, stamp, img)) => {
                    self.pending.remove(&path);
                    if img.size == [0, 0] {
                        self.failed.insert(path);
                        continue;
                    }
                    let tex = ctx.load_texture(
                        format!("thumb:{}", path.display()),
                        img,
                        egui::TextureOptions::LINEAR,
                    );
                    if self.map.len() > 300 {
                        self.map.clear();
                    }
                    self.map.insert(path, (stamp, tex));
                }
                Err(mpsc::TryRecvError::Empty) => break,
                Err(mpsc::TryRecvError::Disconnected) => {
                    self.rx = None;
                    break;
                }
            }
        }
    }

    pub fn get(
        &mut self,
        ctx: &egui::Context,
        path: &Path,
        stamp: u64,
    ) -> Option<egui::TextureHandle> {
        if let Some((s, t)) = self.map.get(path) {
            if *s == stamp {
                return Some(t.clone());
            }
        }
        if self.failed.contains(path) || self.pending.contains(path) {
            return None;
        }
        if self.tx.is_none() {
            let (tx, rx) = mpsc::channel();
            self.tx = Some(tx);
            self.rx = Some(rx);
        }
        let Some(tx) = self.tx.clone() else {
            return None;
        };
        self.pending.insert(path.to_path_buf());
        let p = path.to_path_buf();
        let ctx2 = ctx.clone();
        std::thread::spawn(move || {
            let img = image::open(&p)
                .map(|img| {
                    let thumb = img.thumbnail(96, 96);
                    let rgba = thumb.to_rgba8();
                    let (w, h) = rgba.dimensions();
                    egui::ColorImage::from_rgba_unmultiplied(
                        [w as usize, h as usize],
                        rgba.as_raw(),
                    )
                })
                .unwrap_or_else(|_| egui::ColorImage::new([0, 0], egui::Color32::TRANSPARENT));
            let _ = tx.send((p, stamp, img));
            ctx2.request_repaint();
        });
        None
    }
}

pub struct BkysApp {
    pub tabs: Vec<Tab>,
    pub active: usize,
    pub view: ViewMode,
    pub show_preview: bool,
    pub dark: bool,
    pub favorites: Vec<PathBuf>,
    pub known_folders: Vec<KnownFolder>,
    pub drives: Vec<Drive>,
    pub disk_info: Option<(u64, u64)>,
    last_drives_refresh: Instant,
    pub icons: IconCache,
    pub path_edit: String,
    pub path_editing: bool,
    pub path_focus: bool,
    pub search_input: String,
    pub clipboard: Option<Clipboard>,
    pub dialog: Option<Dialog>,
    pub preview: PreviewState,
    pub thumbs: ThumbCache,
    pub status_msg: Option<String>,
    pub show_about: bool,
    pub op_rx: Option<Receiver<String>>,
    refresh_after_task: bool,
    pub config: Config,
    focused_dialog: bool,
    pub filter_focus: bool,
    pub search: Option<SearchState>,
    last_watch: Instant,
    dir_stamp: Option<std::time::SystemTime>,
    #[cfg(debug_assertions)]
    screenshot_path: Option<PathBuf>,
    #[cfg(debug_assertions)]
    test_script: Option<TestScript>,
}

#[cfg(debug_assertions)]
pub struct TestScript {
    lines: Vec<String>,
    pos: usize,
    wait_frames: usize,
    wait_until: Option<Instant>,
}

impl BkysApp {
    pub fn new(cc: &eframe::CreationContext<'_>) -> Self {
        install_fonts(&cc.egui_ctx);
        let cfg = config::load();
        crate::ui::theme::apply(&cc.egui_ctx, cfg.dark);

        let mut paths: Vec<PathBuf> = cfg
            .last_tabs
            .iter()
            .filter(|p| p.is_dir())
            .cloned()
            .collect();
        if paths.is_empty() {
            paths.push(default_home());
        }

        let mut tabs = Vec::new();
        for p in &paths {
            tabs.push(Tab::new(p.clone(), cfg.sort, cfg.ascending));
        }
        let active = cfg.active_tab.min(tabs.len().saturating_sub(1));

        let mut app = Self {
            tabs,
            active,
            view: cfg.view,
            show_preview: cfg.show_preview,
            dark: cfg.dark,
            favorites: cfg.favorites.clone(),
            known_folders: shell::known_folders(),
            drives: shell::drives(),
            disk_info: None,
            last_drives_refresh: Instant::now(),
            icons: IconCache::new(),
            path_edit: String::new(),
            path_editing: false,
            path_focus: false,
            search_input: String::new(),
            clipboard: None,
            dialog: None,
            preview: PreviewState::default(),
            thumbs: ThumbCache::default(),
            status_msg: None,
            show_about: false,
            op_rx: None,
            refresh_after_task: false,
            config: cfg,
            focused_dialog: false,
            filter_focus: false,
            search: None,
            last_watch: Instant::now(),
            dir_stamp: None,
            #[cfg(debug_assertions)]
            screenshot_path: std::env::var_os("BKYS_SCREENSHOT").map(PathBuf::from),
            #[cfg(debug_assertions)]
            test_script: std::env::var_os("BKYS_SCRIPT")
                .and_then(|p| std::fs::read_to_string(p).ok())
                .map(|s| TestScript {
                    lines: s
                        .lines()
                        .map(|l| l.trim().trim_start_matches('\u{feff}').to_string())
                        .filter(|l| !l.is_empty() && !l.starts_with('#'))
                        .collect(),
                    pos: 0,
                    wait_frames: 0,
                    wait_until: None,
                }),
        };

        for i in 0..app.tabs.len() {
            app.load_tab(i);
        }
        app.path_edit = app.tabs[app.active].path.display().to_string();
        app
    }

    // ------------------------------------------------------------ tabs / loading

    pub fn load_tab(&mut self, idx: usize) {
        let (path, sort, asc) = {
            let t = &self.tabs[idx];
            (t.path.clone(), t.sort, t.ascending)
        };
        match fs::read_entries(&path, sort, asc) {
            Ok(entries) => {
                let t = &mut self.tabs[idx];
                t.entries = entries;
                t.error = None;
                t.selection.clear();
                t.anchor = None;
                t.rebuild_visible();
            }
            Err(e) => {
                let t = &mut self.tabs[idx];
                t.entries.clear();
                t.visible.clear();
                t.selection.clear();
                t.error = Some(format!("无法打开该位置：{}", e));
            }
        }
        if idx == self.active {
            self.dir_stamp = std::fs::metadata(&path).and_then(|m| m.modified()).ok();
            self.disk_info = shell::disk_space(&path);
        }
    }

    fn check_dir_change(&mut self) {
        if self.search.is_some() || self.dialog.is_some() || self.op_rx.is_some() {
            return;
        }
        if self.last_watch.elapsed() < Duration::from_secs(2) {
            return;
        }
        self.last_watch = Instant::now();
        let path = self.tabs[self.active].path.clone();
        let stamp = std::fs::metadata(&path).and_then(|m| m.modified()).ok();
        if stamp != self.dir_stamp {
            self.load_tab(self.active);
        }
    }

    pub fn resolve(&self, path: PathBuf) -> PathBuf {
        if path.is_absolute() {
            path
        } else {
            self.tabs[self.active].path.join(path)
        }
    }

    pub fn navigate(&mut self, path: PathBuf) {
        self.cancel_search();
        let p = self.resolve(path);
        if !p.is_dir() {
            self.status_msg = Some(format!("路径不存在：{}", p.display()));
            return;
        }
        let i = self.active;
        {
            let t = &mut self.tabs[i];
            t.history.truncate(t.hist_pos + 1);
            if t.path != p {
                t.history.push(p.clone());
                t.hist_pos = t.history.len() - 1;
            }
            t.path = p.clone();
            t.filter.clear();
        }
        self.load_tab(i);
        self.path_edit = p.display().to_string();
        self.path_editing = false;
        self.search_input.clear();
        self.status_msg = None;
        self.save_config();
    }

    fn back(&mut self) {
        self.cancel_search();
        let i = self.active;
        let pos = match self.tabs[i].hist_pos.checked_sub(1) {
            Some(p) => p,
            None => return,
        };
        {
            let t = &mut self.tabs[i];
            t.hist_pos = pos;
            t.path = t.history[pos].clone();
            t.filter.clear();
        }
        self.load_tab(i);
        self.path_edit = self.tabs[i].path.display().to_string();
        self.path_editing = false;
        self.search_input.clear();
        self.save_config();
    }

    fn forward(&mut self) {
        self.cancel_search();
        let i = self.active;
        let next = self.tabs[i].hist_pos + 1;
        if next >= self.tabs[i].history.len() {
            return;
        }
        {
            let t = &mut self.tabs[i];
            t.hist_pos = next;
            t.path = t.history[next].clone();
            t.filter.clear();
        }
        self.load_tab(i);
        self.path_edit = self.tabs[i].path.display().to_string();
        self.path_editing = false;
        self.search_input.clear();
        self.save_config();
    }

    fn up(&mut self) {
        let path = self.tabs[self.active].path.clone();
        if let Some(parent) = path.parent() {
            let p = parent.to_path_buf();
            if !p.as_os_str().is_empty() {
                self.navigate(p);
            }
        }
    }

    fn refresh(&mut self) {
        self.cancel_search();
        let i = self.active;
        self.load_tab(i);
        self.status_msg = Some("已刷新".to_string());
    }

    fn open_index(&mut self, idx: usize) {
        let entry = {
            let t = &self.tabs[self.active];
            match t.entries.get(idx) {
                Some(e) => e.clone(),
                None => return,
            }
        };
        if entry.is_dir {
            self.navigate(entry.path);
        } else {
            shell::open_path(&entry.path);
        }
    }

    fn open_selected(&mut self) {
        let t = &self.tabs[self.active];
        let sel = t.selected_entries();
        if sel.len() == 1 {
            let e = sel[0].clone();
            drop(sel);
            if e.is_dir {
                self.navigate(e.path);
            } else {
                shell::open_path(&e.path);
            }
        }
    }

    // ------------------------------------------------------------ selection

    pub fn selected_paths(&self) -> Vec<PathBuf> {
        let t = &self.tabs[self.active];
        t.visible
            .iter()
            .filter_map(|&i| t.entries.get(i))
            .filter(|e| t.selection.contains(&e.path))
            .map(|e| e.path.clone())
            .collect()
    }

    fn select_index(&mut self, idx: usize, ctrl: bool, shift: bool) {
        let i = self.active;
        let t = &mut self.tabs[i];
        let Some(entry) = t.entries.get(idx) else {
            return;
        };
        let path = entry.path.clone();
        if shift {
            let visible = t.visible.clone();
            let pos_idx = visible.iter().position(|&v| v == idx);
            let pos_anchor = t
                .anchor
                .and_then(|a| visible.iter().position(|&v| v == a))
                .or(pos_idx);
            if let (Some(a), Some(b)) = (pos_anchor, pos_idx) {
                let (lo, hi) = if a <= b { (a, b) } else { (b, a) };
                t.selection.clear();
                for &vi in &visible[lo..=hi] {
                    if let Some(e) = t.entries.get(vi) {
                        t.selection.insert(e.path.clone());
                    }
                }
            }
            if t.anchor.is_none() {
                t.anchor = Some(idx);
            }
        } else if ctrl {
            if t.selection.contains(&path) {
                t.selection.remove(&path);
            } else {
                t.selection.insert(path);
            }
            t.anchor = Some(idx);
        } else {
            t.selection.clear();
            t.selection.insert(path);
            t.anchor = Some(idx);
        }
    }

    fn select_all(&mut self) {
        let i = self.active;
        let t = &mut self.tabs[i];
        t.selection.clear();
        for &vi in &t.visible {
            if let Some(e) = t.entries.get(vi) {
                t.selection.insert(e.path.clone());
            }
        }
        t.anchor = t.visible.first().copied();
    }

    fn clear_filter(&mut self) {
        let i = self.active;
        let t = &mut self.tabs[i];
        t.filter.clear();
        t.selection.clear();
        t.rebuild_visible();
        self.search_input.clear();
        self.path_editing = false;
    }

    // ------------------------------------------------------------ file operations

    fn copy_selection(&mut self, cut: bool) {
        let paths = self.selected_paths();
        if paths.is_empty() {
            return;
        }
        let n = paths.len();
        self.clipboard = Some(Clipboard { paths, cut });
        self.status_msg = Some(if cut {
            format!("已剪切 {} 项", n)
        } else {
            format!("已复制 {} 项", n)
        });
    }

    fn paste(&mut self, ctx: &egui::Context) {
        let Some(clip) = self.clipboard.take() else {
            return;
        };
        let dest = self.tabs[self.active].path.clone();
        let cut = clip.cut;
        let items: Vec<(PathBuf, PathBuf)> = clip
            .paths
            .iter()
            .filter_map(|src| {
                let name = src.file_name()?.to_string_lossy().to_string();
                if src.parent() == Some(dest.as_path()) {
                    let target = fs::unique_child(&dest, &name);
                    Some((src.clone(), target))
                } else {
                    let target = fs::unique_child(&dest, &name);
                    Some((src.clone(), target))
                }
            })
            .collect();
        if items.is_empty() {
            return;
        }
        if cut {
            self.clipboard = None;
        } else {
            let paths = clip.paths.clone();
            self.clipboard = Some(Clipboard { paths, cut });
        }

        let n = items.len();
        self.status_msg = Some(if cut {
            format!("正在移动 {} 项…", n)
        } else {
            format!("正在复制 {} 项…", n)
        });
        self.refresh_after_task = true;
        let (tx, rx) = mpsc::channel();
        self.op_rx = Some(rx);
        let ctx2 = ctx.clone();
        std::thread::spawn(move || {
            let mut failed = 0usize;
            for (src, dst) in items {
                let r = if cut {
                    fs::move_item(&src, &dst)
                } else {
                    fs::copy_item(&src, &dst)
                };
                if r.is_err() {
                    failed += 1;
                }
            }
            let verb = if cut { "移动" } else { "复制" };
            let msg = if failed == 0 {
                format!("{}完成，共 {} 项", verb, n)
            } else {
                format!("{}完成，失败 {} 项", verb, failed)
            };
            let _ = tx.send(msg);
            ctx2.request_repaint();
        });
    }

    fn start_search(&mut self, ctx: &egui::Context) {
        let i = self.active;
        let query = self.tabs[i].filter.trim().to_string();
        if query.is_empty() {
            self.status_msg = Some("请先在搜索框输入关键字".to_string());
            return;
        }
        if self.search_input.trim() != query {
            self.search_input = query.clone();
        }
        self.cancel_search();
        let root = self.tabs[i].path.clone();
        let results = Arc::new(Mutex::new(Vec::new()));
        let done = Arc::new(AtomicBool::new(false));
        let cancel = Arc::new(AtomicBool::new(false));
        {
            let r = results.clone();
            let d = done.clone();
            let c = cancel.clone();
            let ctx2 = ctx.clone();
            let dir = root.clone();
            let lower = query.to_lowercase();
            std::thread::spawn(move || {
                let mut out = Vec::new();
                crate::fs::search_recursive(&dir, &lower, &mut out, &c, 5000);
                if let Ok(mut g) = r.lock() {
                    *g = out;
                }
                d.store(true, Ordering::Relaxed);
                ctx2.request_repaint();
            });
        }
        self.search = Some(SearchState {
            query,
            root,
            results,
            done,
            cancel,
            shown: 0,
            finished: false,
        });
        self.status_msg = Some("正在搜索…".to_string());
    }

    fn exit_search(&mut self) {
        self.cancel_search();
        let i = self.active;
        self.tabs[i].filter.clear();
        self.search_input.clear();
        self.load_tab(i);
        self.status_msg = Some("已退出搜索".to_string());
    }

    fn cancel_search(&mut self) {
        if let Some(s) = self.search.take() {
            s.cancel.store(true, Ordering::Relaxed);
        }
    }

    pub fn poll_search(&mut self, ctx: &egui::Context) {
        let Some(s) = &self.search else {
            return;
        };
        let done = s.done.load(Ordering::Relaxed);
        let len = s.results.lock().map(|g| g.len()).unwrap_or(0);
        let changed = len != s.shown;
        let finished = s.finished;
        if changed {
            let entries = match s.results.lock() {
                Ok(g) => g.clone(),
                Err(_) => Vec::new(),
            };
            let (sort, asc) = {
                let t = &self.tabs[self.active];
                (t.sort, t.ascending)
            };
            let mut entries = entries;
            crate::fs::sort_entries(&mut entries, sort, asc);
            let t = &mut self.tabs[self.active];
            t.entries = entries;
            t.selection.clear();
            t.anchor = None;
            t.rebuild_visible();
            if let Some(s) = &mut self.search {
                s.shown = len;
            }
            self.status_msg = Some(format!("搜索中… 已找到 {} 项", len));
        }
        if done && !finished {
            if let Some(s) = &mut self.search {
                s.finished = true;
            }
            self.status_msg = Some(format!("搜索完成，共 {} 项", len));
        }
        if !done {
            ctx.request_repaint_after(Duration::from_millis(200));
        }
    }

    fn start_delete(&mut self, permanent: bool) {
        let paths = self.selected_paths();
        if paths.is_empty() {
            return;
        }
        self.dialog = Some(Dialog::Delete { paths, permanent });
    }

    fn apply_dialog(&mut self, dialog: Dialog) {
        match dialog {
            Dialog::Rename { path, name } => {
                let name = name.trim().to_string();
                if name.is_empty() || name.contains('\\') || name.contains('/') {
                    self.status_msg = Some("名称无效".to_string());
                    return;
                }
                let Some(parent) = path.parent() else {
                    return;
                };
                let target = parent.join(&name);
                if target == path {
                    return;
                }
                if target.exists() {
                    self.status_msg = Some(format!("“{}”已存在", name));
                    return;
                }
                match std::fs::rename(&path, &target) {
                    Ok(()) => {
                        self.status_msg = Some("已重命名".to_string());
                        self.load_tab(self.active);
                    }
                    Err(e) => {
                        self.status_msg = Some(format!("重命名失败：{}", e));
                    }
                }
            }
            Dialog::NewFolder { parent, name } => {
                let name = name.trim().to_string();
                if name.is_empty() || name.contains('\\') || name.contains('/') {
                    self.status_msg = Some("名称无效".to_string());
                    return;
                }
                let target = parent.join(&name);
                match std::fs::create_dir(&target) {
                    Ok(()) => {
                        self.status_msg = Some("已新建文件夹".to_string());
                        self.load_tab(self.active);
                    }
                    Err(e) => {
                        self.status_msg = Some(format!("新建失败：{}", e));
                    }
                }
            }
            Dialog::Delete { paths, permanent } => {
                let n = paths.len();
                let mut ok = true;
                if !permanent {
                    ok = shell::recycle(&paths);
                }
                if permanent || !ok {
                    let mut failed = 0;
                    for p in &paths {
                        if fs::remove_item(p).is_err() {
                            failed += 1;
                        }
                    }
                    self.status_msg = Some(if failed == 0 {
                        format!("已永久删除 {} 项", n)
                    } else {
                        format!("删除完成，失败 {} 项", failed)
                    });
                } else {
                    self.status_msg = Some(format!("已移到回收站（{} 项）", n));
                }
                self.load_tab(self.active);
            }
        }
    }

    // ------------------------------------------------------------ preview

    pub fn ensure_preview(&mut self, ctx: &egui::Context) {
        let entry = {
            let t = &self.tabs[self.active];
            let sel: Vec<Entry> = t.selected_entries().into_iter().cloned().collect();
            if sel.len() == 1 {
                Some(sel[0].clone())
            } else {
                None
            }
        };
        let Some(e) = entry else {
            if self.preview.key.is_some() {
                self.preview = PreviewState::default();
            }
            return;
        };
        let stamp = e
            .modified
            .and_then(|m| m.duration_since(std::time::UNIX_EPOCH).ok())
            .map(|d| d.as_secs())
            .unwrap_or(0);
        let key = (e.path.clone(), stamp);
        if self.preview.key.as_ref() == Some(&key) {
            return;
        }
        self.preview = PreviewState {
            key: Some(key),
            ..Default::default()
        };
        if e.is_dir {
            return;
        }
        if e.size > 64 * 1024 * 1024 {
            self.preview.error = Some("文件过大，已跳过预览".to_string());
            return;
        }
        if matches!(
            e.ext.as_str(),
            "png" | "jpg" | "jpeg" | "gif" | "bmp" | "webp" | "ico"
        ) {
            match std::fs::read(&e.path) {
                Ok(bytes) => match image::load_from_memory(&bytes) {
                    Ok(img) => {
                        let img = if img.width() > 1600 || img.height() > 1200 {
                            img.resize(1600, 1200, image::imageops::FilterType::Triangle)
                        } else {
                            img
                        };
                        let rgba = img.to_rgba8();
                        let (w, h) = (rgba.width() as usize, rgba.height() as usize);
                        let tex = ctx.load_texture(
                            format!("preview:{}", e.path.display()),
                            egui::ColorImage::from_rgba_unmultiplied([w, h], rgba.as_raw()),
                            egui::TextureOptions::LINEAR,
                        );
                        self.preview.image_size = Some((w as u32, h as u32));
                        self.preview.texture = Some(tex);
                    }
                    Err(_) => self.preview.error = Some("无法解析该图片".to_string()),
                },
                Err(_) => self.preview.error = Some("无法读取文件".to_string()),
            }
        } else if fs::is_text_ext(&e.ext) {
            match std::fs::read(&e.path) {
                Ok(mut bytes) => {
                    bytes.truncate(128 * 1024);
                    if bytes.contains(&0) {
                        self.preview.error = Some("二进制文件，不支持文本预览".to_string());
                    } else {
                        self.preview.text = Some(String::from_utf8_lossy(&bytes).to_string());
                    }
                }
                Err(_) => self.preview.error = Some("无法读取文件".to_string()),
            }
        }
    }

    // ------------------------------------------------------------ config

    pub fn save_config(&mut self) {
        self.config.favorites = self.favorites.clone();
        self.config.last_tabs = self.tabs.iter().map(|t| t.path.clone()).collect();
        self.config.active_tab = self.active;
        self.config.view = self.view;
        self.config.show_preview = self.show_preview;
        self.config.dark = self.dark;
        if let Some(t) = self.tabs.get(self.active) {
            self.config.sort = t.sort;
            self.config.ascending = t.ascending;
        }
        config::save(&self.config);
    }

    // ------------------------------------------------------------ actions

    pub fn handle(&mut self, ctx: &egui::Context, act: Act) {
        match act {
            Act::Navigate(p) => self.navigate(p),
            Act::Back => self.back(),
            Act::Forward => self.forward(),
            Act::Up => self.up(),
            Act::Refresh => self.refresh(),
            Act::Open(idx) => self.open_index(idx),
            Act::OpenNewTab(idx) => {
                let path = {
                    let t = &self.tabs[self.active];
                    match t.entries.get(idx) {
                        Some(e) if e.is_dir => e.path.clone(),
                        _ => return,
                    }
                };
                self.new_tab_at(&path);
            }
            Act::OpenSelected => self.open_selected(),
            Act::SelectOnly(idx) => self.select_index(idx, false, false),
            Act::Click {
                idx,
                ctrl,
                shift,
                double,
            } => {
                self.select_index(idx, ctrl, shift);
                if double {
                    self.open_index(idx);
                }
            }
            Act::SelectAll => self.select_all(),
            Act::OpenWith(idx) => {
                let path = self.tabs[self.active]
                    .entries
                    .get(idx)
                    .map(|e| e.path.clone());
                if let Some(p) = path {
                    shell::open_with(&p);
                }
            }
            Act::Copy => self.copy_selection(false),
            Act::Cut => self.copy_selection(true),
            Act::Paste => self.paste(ctx),
            Act::Delete { permanent } => self.start_delete(permanent),
            Act::Rename => {
                let entry = {
                    let t = &self.tabs[self.active];
                    let sel = t.selected_entries();
                    if sel.len() == 1 {
                        Some(sel[0].clone())
                    } else {
                        None
                    }
                };
                if let Some(e) = entry {
                    self.dialog = Some(Dialog::Rename {
                        path: e.path.clone(),
                        name: e.name.clone(),
                    });
                    self.focused_dialog = false;
                }
            }
            Act::NewFolder => {
                let parent = self.tabs[self.active].path.clone();
                self.dialog = Some(Dialog::NewFolder {
                    parent,
                    name: "新建文件夹".to_string(),
                });
                self.focused_dialog = false;
            }
            Act::CopyPath => {
                let path = {
                    let t = &self.tabs[self.active];
                    t.entries
                        .iter()
                        .find(|e| t.selection.contains(&e.path))
                        .map(|e| e.path.clone())
                };
                if let Some(p) = path {
                    ctx.copy_text(p.display().to_string());
                    self.status_msg = Some("路径已复制".to_string());
                }
            }
            Act::Properties => {
                for p in self.selected_paths().iter().take(1) {
                    shell::show_properties(p);
                }
            }
            Act::AddFavorite(p) => {
                if !self.favorites.contains(&p) {
                    self.favorites.push(p);
                    self.save_config();
                    self.status_msg = Some("已添加到收藏".to_string());
                }
            }
            Act::RemoveFavorite(p) => {
                self.favorites.retain(|f| f != &p);
                self.save_config();
            }
            Act::SetSort(key) => {
                let i = self.active;
                let t = &mut self.tabs[i];
                if t.sort == key {
                    t.ascending = !t.ascending;
                } else {
                    t.sort = key;
                    t.ascending = true;
                }
                let (k, a) = (t.sort, t.ascending);
                fs::sort_entries(&mut t.entries, k, a);
                t.rebuild_visible();
                self.save_config();
            }
            Act::SetView(v) => {
                self.view = v;
                self.save_config();
            }
            Act::NewTab => {
                let p = self.tabs[self.active].path.clone();
                self.new_tab_at(&p);
            }
            Act::CloseTab(i) => {
                self.cancel_search();
                if self.tabs.len() <= 1 {
                    ctx.send_viewport_cmd(egui::ViewportCommand::Close);
                    return;
                }
                self.tabs.remove(i);
                if self.active >= self.tabs.len() {
                    self.active = self.tabs.len() - 1;
                } else if i < self.active {
                    self.active -= 1;
                }
                self.path_edit = self.tabs[self.active].path.display().to_string();
                self.load_tab(self.active);
                self.save_config();
            }
            Act::ActivateTab(i) => {
                if i < self.tabs.len() {
                    if self.search.is_some() {
                        let old = self.active;
                        self.cancel_search();
                        self.load_tab(old);
                    }
                    self.active = i;
                    self.path_edit = self.tabs[i].path.display().to_string();
                    self.path_editing = false;
                    self.search_input = self.tabs[i].filter.clone();
                    self.disk_info = shell::disk_space(&self.tabs[i].path);
                    self.save_config();
                }
            }
            Act::TogglePreview => {
                self.show_preview = !self.show_preview;
                if !self.show_preview {
                    self.preview = PreviewState::default();
                }
                self.save_config();
            }
            Act::ToggleDark => {
                self.dark = !self.dark;
                crate::ui::theme::apply(ctx, self.dark);
                self.save_config();
            }
            Act::About => {
                self.show_about = true;
            }
            Act::ClearFilter => self.clear_filter(),
            Act::FocusFilter => {
                self.filter_focus = true;
            }
            Act::EditPath => {
                self.path_edit = self.tabs[self.active].path.display().to_string();
                self.path_editing = true;
                self.path_focus = true;
            }
            Act::StartSearch => self.start_search(ctx),
            Act::ExitSearch => self.exit_search(),
        }
    }

    fn new_tab_at(&mut self, path: &Path) {
        if self.search.is_some() {
            let i = self.active;
            self.cancel_search();
            self.load_tab(i);
        }
        let (sort, asc) = {
            let t = &self.tabs[self.active];
            (t.sort, t.ascending)
        };
        let tab = Tab::new(path.to_path_buf(), sort, asc);
        let pos = self.active + 1;
        self.tabs.insert(pos, tab);
        self.active = pos;
        self.load_tab(pos);
        self.path_edit = path.display().to_string();
        self.save_config();
    }

    // ------------------------------------------------------------ shortcuts

    pub fn shortcut_acts(&self, ctx: &egui::Context) -> Vec<Act> {
        let mut acts = Vec::new();
        if ctx.wants_keyboard_input() {
            return acts;
        }
        let keys = |k: egui::Key| ctx.input(|i| i.key_pressed(k));
        let (ctrl, alt, shift) = ctx.input(|i| {
            (
                i.modifiers.ctrl,
                i.modifiers.alt,
                i.modifiers.shift,
            )
        });

        if ctrl && keys(egui::Key::T) {
            acts.push(Act::NewTab);
        }
        if ctrl && keys(egui::Key::W) {
            acts.push(Act::CloseTab(self.active));
        }
        if ctrl && keys(egui::Key::A) {
            acts.push(Act::SelectAll);
        }
        if ctrl && keys(egui::Key::C) {
            acts.push(Act::Copy);
        }
        if ctrl && keys(egui::Key::X) {
            acts.push(Act::Cut);
        }
        if ctrl && keys(egui::Key::V) {
            acts.push(Act::Paste);
        }
        if ctrl && !shift && keys(egui::Key::F) {
            acts.push(Act::FocusFilter);
        }
        if ctrl && keys(egui::Key::L) {
            acts.push(Act::EditPath);
        }
        if ctrl && keys(egui::Key::P) {
            acts.push(Act::TogglePreview);
        }
        if ctrl && shift && keys(egui::Key::N) {
            acts.push(Act::NewFolder);
        }
        if ctrl && shift && keys(egui::Key::F) {
            acts.push(Act::StartSearch);
        }
        if alt && keys(egui::Key::ArrowLeft) {
            acts.push(Act::Back);
        }
        if alt && keys(egui::Key::ArrowRight) {
            acts.push(Act::Forward);
        }
        if alt && keys(egui::Key::ArrowUp) {
            acts.push(Act::Up);
        }
        if keys(egui::Key::F2) {
            acts.push(Act::Rename);
        }
        if keys(egui::Key::F5) {
            acts.push(Act::Refresh);
        }
        if keys(egui::Key::Delete) {
            acts.push(Act::Delete { permanent: shift });
        }
        if keys(egui::Key::Enter) {
            acts.push(Act::OpenSelected);
        }
        if keys(egui::Key::Backspace) {
            acts.push(Act::Up);
        }
        if keys(egui::Key::Escape) {
            acts.push(Act::ClearFilter);
        }
        acts
    }

    // ------------------------------------------------------------ dialogs

    pub fn ui_dialogs(&mut self, ctx: &egui::Context) {
        if self.show_about {
            let mut open = true;
            egui::Window::new("关于 bkysfiles")
                .collapsible(false)
                .resizable(false)
                .open(&mut open)
                .anchor(egui::Align2::CENTER_CENTER, [0.0, 0.0])
                .show(ctx, |ui| {
                    ui.set_min_width(300.0);
                    ui.label(format!("bkysfiles {}", env!("CARGO_PKG_VERSION")));
                    ui.label("轻量原生 Windows 文件管理器");
                    ui.label("Rust + egui · MIT License");
                    ui.add_space(6.0);
                    ui.label("快捷键：Ctrl+C/X/V 复制剪切粘贴，F2 重命名，F5 刷新，Delete 删除");
                });
            if !open {
                self.show_about = false;
            }
        }

        let Some(mut dialog) = self.dialog.take() else {
            return;
        };
        let mut outcome: Option<bool> = None;
        let title = match &dialog {
            Dialog::Rename { .. } => "重命名",
            Dialog::NewFolder { .. } => "新建文件夹",
            Dialog::Delete { .. } => "确认删除",
        };
        egui::Window::new(title)
            .collapsible(false)
            .resizable(false)
            .anchor(egui::Align2::CENTER_CENTER, [0.0, 0.0])
            .show(ctx, |ui| {
                ui.set_min_width(340.0);
                match &mut dialog {
                    Dialog::Rename { name, .. } | Dialog::NewFolder { name, .. } => {
                        let resp = ui.add(
                            egui::TextEdit::singleline(name)
                                .desired_width(f32::INFINITY)
                                .hint_text("名称"),
                        );
                        if !self.focused_dialog {
                            resp.request_focus();
                            self.focused_dialog = true;
                        }
                        ui.add_space(8.0);
                        ui.horizontal(|ui| {
                            ui.spacing_mut().item_spacing.x = 8.0;
                            let p = crate::ui::theme::palette(self.dark);
                            if crate::ui::theme::primary_button(ui, p, "确定").clicked() {
                                outcome = Some(true);
                            }
                            if crate::ui::theme::secondary_button(ui, p, "取消").clicked() {
                                outcome = Some(false);
                            }
                        });
                        if ui.input(|i| i.key_pressed(egui::Key::Enter)) {
                            outcome = Some(true);
                        }
                        if ui.input(|i| i.key_pressed(egui::Key::Escape)) {
                            outcome = Some(false);
                        }
                    }
                    Dialog::Delete { paths, permanent } => {
                        ui.label(format!("确定要删除以下 {} 个项目吗？", paths.len()));
                        for p in paths.iter().take(6) {
                            let name = p
                                .file_name()
                                .map(|s| s.to_string_lossy().to_string())
                                .unwrap_or_else(|| p.display().to_string());
                            ui.label(format!("  · {}", name));
                        }
                        if paths.len() > 6 {
                            ui.label(format!("  … 以及另外 {} 项", paths.len() - 6));
                        }
                        ui.add_space(6.0);
                        ui.label(if *permanent {
                            "这些项目将被永久删除，且无法恢复。"
                        } else {
                            "这些项目将被移到回收站。"
                        });
                        ui.add_space(8.0);
                        ui.horizontal(|ui| {
                            ui.spacing_mut().item_spacing.x = 8.0;
                            let p = crate::ui::theme::palette(self.dark);
                            let label = if *permanent { "永久删除" } else { "删除" };
                            if crate::ui::theme::primary_button(ui, p, label).clicked() {
                                outcome = Some(true);
                            }
                            if crate::ui::theme::secondary_button(ui, p, "取消").clicked() {
                                outcome = Some(false);
                            }
                        });
                        if ui.input(|i| i.key_pressed(egui::Key::Enter)) {
                            outcome = Some(true);
                        }
                        if ui.input(|i| i.key_pressed(egui::Key::Escape)) {
                            outcome = Some(false);
                        }
                    }
                }
            });

        match outcome {
            Some(true) => {
                self.focused_dialog = false;
                self.apply_dialog(dialog);
            }
            Some(false) => {
                self.focused_dialog = false;
            }
            None => {
                self.dialog = Some(dialog);
            }
        }
    }

    // ------------------------------------------------------------ background tasks

    pub fn poll_tasks(&mut self) {
        let mut disconnected = false;
        let mut last_msg = None;
        if let Some(rx) = &self.op_rx {
            loop {
                match rx.try_recv() {
                    Ok(msg) => last_msg = Some(msg),
                    Err(mpsc::TryRecvError::Empty) => break,
                    Err(mpsc::TryRecvError::Disconnected) => {
                        disconnected = true;
                        break;
                    }
                }
            }
        }
        if let Some(msg) = last_msg {
            self.status_msg = Some(msg);
        }
        if disconnected {
            self.op_rx = None;
            if self.refresh_after_task {
                self.refresh_after_task = false;
                let i = self.active;
                self.load_tab(i);
            }
        }
    }

    pub fn refresh_drives_if_needed(&mut self) {
        if self.last_drives_refresh.elapsed() >= Duration::from_secs(10) {
            self.drives = shell::drives();
            self.last_drives_refresh = Instant::now();
        }
    }
}

fn theme_palette(dark: bool) -> crate::ui::theme::Palette {
    crate::ui::theme::palette(dark)
}

fn default_home() -> PathBuf {
    std::env::var_os("USERPROFILE")
        .map(PathBuf::from)
        .filter(|p| p.is_dir())
        .unwrap_or_else(|| PathBuf::from("C:\\"))
}

fn install_fonts(ctx: &egui::Context) {
    let mut fonts = egui::FontDefinitions::default();
    for path in [
        "C:\\Windows\\Fonts\\msyh.ttc",
        "C:\\Windows\\Fonts\\simhei.ttf",
        "C:\\Windows\\Fonts\\Deng.ttf",
    ] {
        if let Ok(bytes) = std::fs::read(path) {
            fonts
                .font_data
                .insert("cjk".to_owned(), egui::FontData::from_owned(bytes).into());
            fonts
                .families
                .entry(egui::FontFamily::Proportional)
                .or_default()
                .insert(0, "cjk".to_owned());
            fonts
                .families
                .entry(egui::FontFamily::Monospace)
                .or_default()
                .push("cjk".to_owned());
            break;
        }
    }
    ctx.set_fonts(fonts);
}

impl eframe::App for BkysApp {
    fn update(&mut self, ctx: &egui::Context, _frame: &mut eframe::Frame) {
        self.poll_tasks();
        self.refresh_drives_if_needed();
        self.check_dir_change();
        self.thumbs.poll(ctx);
        #[cfg(debug_assertions)]
        self.run_test_script(ctx);
        #[cfg(debug_assertions)]
        self.capture_screenshot(ctx);

        let mut acts: Vec<Act> = Vec::new();
        if self.dialog.is_none() && !self.show_about {
            acts.extend(self.shortcut_acts(ctx));
        }

        egui::TopBottomPanel::top("tabs")
            .frame(
                egui::Frame::none()
                    .fill(theme_palette(self.dark).bg)
                    .inner_margin(egui::Margin {
                        left: 8.0,
                        right: 8.0,
                        top: 6.0,
                        bottom: 0.0,
                    }),
            )
            .show(ctx, |ui| {
                self.ui_tabs(ui, &mut acts);
            });
        egui::TopBottomPanel::top("favorites")
            .frame(
                egui::Frame::none()
                    .fill(theme_palette(self.dark).panel)
                    .inner_margin(egui::Margin::symmetric(10.0, 3.0)),
            )
            .show(ctx, |ui| {
                self.ui_favorites_bar(ui, &mut acts);
            });
        egui::TopBottomPanel::top("actions")
            .frame(
                egui::Frame::none()
                    .fill(theme_palette(self.dark).panel)
                    .inner_margin(egui::Margin::symmetric(10.0, 6.0)),
            )
            .show(ctx, |ui| {
                self.ui_action_bar(ui, &mut acts);
            });
        egui::TopBottomPanel::top("nav")
            .frame(
                egui::Frame::none()
                    .fill(theme_palette(self.dark).panel)
                    .inner_margin(egui::Margin {
                        left: 10.0,
                        right: 10.0,
                        top: 0.0,
                        bottom: 8.0,
                    }),
            )
            .show(ctx, |ui| {
                self.ui_nav_bar(ui, &mut acts);
            });
        egui::TopBottomPanel::bottom("status")
            .frame(
                egui::Frame::none()
                    .fill(theme_palette(self.dark).header)
                    .inner_margin(egui::Margin::symmetric(12.0, 3.0)),
            )
            .show(ctx, |ui| {
                self.ui_status(ui);
            });
        if self.show_preview {
            egui::SidePanel::right("preview")
                .resizable(false)
                .default_width(300.0)
                .min_width(220.0)
                .frame(
                    egui::Frame::none()
                        .fill(theme_palette(self.dark).panel)
                        .inner_margin(egui::Margin::symmetric(12.0, 10.0)),
                )
                .show(ctx, |ui| {
                    self.ui_preview(ui);
                });
        }
        egui::SidePanel::left("sidebar")
            .resizable(false)
            .default_width(200.0)
            .min_width(150.0)
            .max_width(360.0)
            .frame(
                egui::Frame::none()
                    .fill(theme_palette(self.dark).panel)
                    .inner_margin(egui::Margin::symmetric(8.0, 6.0)),
            )
            .show(ctx, |ui| {
                self.ui_sidebar(ui, &mut acts);
            });
        egui::CentralPanel::default()
            .frame(
                egui::Frame::none()
                    .fill(theme_palette(self.dark).panel)
                    .inner_margin(egui::Margin::ZERO),
            )
            .show(ctx, |ui| {
                self.ui_file_list(ui, &mut acts);
            });

        for act in acts {
            self.handle(ctx, act);
        }
        self.poll_search(ctx);
        self.ui_dialogs(ctx);
        ctx.request_repaint_after(Duration::from_secs(1));
    }

    fn on_exit(&mut self, _gl: Option<&eframe::glow::Context>) {
        self.save_config();
    }
}

impl BkysApp {
    #[cfg(debug_assertions)]
    fn run_test_script(&mut self, ctx: &egui::Context) {
        if self.test_script.is_none() {
            return;
        }
        ctx.request_repaint();
        if self.screenshot_path.is_some() {
            return;
        }
        let Some(script) = &mut self.test_script else {
            return;
        };
        if script.wait_frames > 0 {
            script.wait_frames -= 1;
            return;
        }
        if let Some(t) = script.wait_until {
            if Instant::now() < t {
                return;
            }
            script.wait_until = None;
        }
        if script.pos >= script.lines.len() {
            self.test_script = None;
            return;
        }
        let line = script.lines[script.pos].clone();
        script.pos += 1;
        if let Some(trace) = std::env::var_os("BKYS_TRACE") {
            use std::io::Write;
            if let Ok(mut f) = std::fs::OpenOptions::new()
                .create(true)
                .append(true)
                .open(trace)
            {
                let _ = writeln!(f, "{} {}", script.pos, line);
            }
        }
        let (cmd, arg) = line.split_once(' ').unwrap_or((line.as_str(), ""));
        match cmd {
            "nav" => self.navigate(PathBuf::from(arg)),
            "search" => {
                if !arg.is_empty() {
                    let i = self.active;
                    self.tabs[i].filter = arg.to_string();
                    self.tabs[i].rebuild_visible();
                }
                self.handle(ctx, Act::StartSearch);
            }
            "exitsearch" => self.handle(ctx, Act::ExitSearch),
            "back" => self.handle(ctx, Act::Back),
            "forward" => self.handle(ctx, Act::Forward),
            "up" => self.handle(ctx, Act::Up),
            "copy" => self.handle(ctx, Act::Copy),
            "cut" => self.handle(ctx, Act::Cut),
            "paste" => self.handle(ctx, Act::Paste),
            "wait" => {
                script.wait_frames = arg.parse().unwrap_or(1);
            }
            "waitsec" => {
                let secs: f32 = arg.parse().unwrap_or(1.0);
                script.wait_until = Some(Instant::now() + Duration::from_secs_f32(secs));
            }
            "waitsearch" => {
                let pending = self
                    .search
                    .as_ref()
                    .map(|s| !s.finished)
                    .unwrap_or(false);
                if pending {
                    script.pos -= 1;
                }
            }
            "tab" => {
                let p = self.tabs[self.active].path.clone();
                self.new_tab_at(&p);
            }
            "close" => self.handle(ctx, Act::CloseTab(self.active)),
            "activate" => {
                if let Ok(i) = arg.parse() {
                    self.handle(ctx, Act::ActivateTab(i));
                }
            }
            "preview" => self.handle(ctx, Act::TogglePreview),
            "view" => {
                let v = match arg {
                    "icons" => ViewMode::Icons,
                    "list" => ViewMode::List,
                    _ => ViewMode::Details,
                };
                self.handle(ctx, Act::SetView(v));
            }
            "sort" => {
                let k = match arg {
                    "date" => SortKey::Modified,
                    "type" => SortKey::Kind,
                    "size" => SortKey::Size,
                    _ => SortKey::Name,
                };
                self.handle(ctx, Act::SetSort(k));
            }
            "filter" => {
                let i = self.active;
                self.tabs[i].filter = arg.to_string();
                self.tabs[i].rebuild_visible();
            }
            "select" => {
                if let Ok(n) = arg.parse::<usize>() {
                    let i = self.active;
                    if let Some(&vi) = self.tabs[i].visible.get(n) {
                        self.select_index(vi, false, false);
                    }
                }
            }
            "selectall" => self.select_all(),
            "clearfilter" => self.handle(ctx, Act::ClearFilter),
            "editpath" => self.handle(ctx, Act::EditPath),
            "dark" => self.handle(ctx, Act::ToggleDark),
            "rename" => self.handle(ctx, Act::Rename),
            "newfolder" => self.handle(ctx, Act::NewFolder),
            "delete" => self.handle(ctx, Act::Delete { permanent: false }),
            "name" => {
                if let Some(d) = &mut self.dialog {
                    match d {
                        Dialog::Rename { name, .. } | Dialog::NewFolder { name, .. } => {
                            *name = arg.to_string()
                        }
                        Dialog::Delete { .. } => {}
                    }
                }
            }
            "confirm" => {
                if let Some(d) = self.dialog.take() {
                    self.apply_dialog(d);
                }
            }
            "cancel" => self.dialog = None,
            "shot" => {
                self.screenshot_path = Some(PathBuf::from(arg));
            }
            "log" => {
                use std::io::Write;
                let t = &self.tabs[self.active];
                let names: Vec<&str> = t
                    .visible
                    .iter()
                    .take(20)
                    .filter_map(|&i| t.entries.get(i))
                    .map(|e| e.name.as_str())
                    .collect();
                let line = format!(
                    "path={} entries={} visible={} selected={} tabs={} view={:?} filter={:?} names={}\n",
                    t.path.display(),
                    t.entries.len(),
                    t.visible.len(),
                    t.selection.len(),
                    self.tabs.len(),
                    self.view,
                    t.filter,
                    names.join("|")
                );
                if let Ok(mut f) = std::fs::OpenOptions::new()
                    .create(true)
                    .append(true)
                    .open(arg)
                {
                    let _ = f.write_all(line.as_bytes());
                }
            }
            "quit" => ctx.send_viewport_cmd(egui::ViewportCommand::Close),
            _ => {}
        }
    }

    #[cfg(debug_assertions)]
    fn capture_screenshot(&mut self, ctx: &egui::Context) {
        let Some(path) = self.screenshot_path.clone() else {
            return;
        };
        let shot = ctx.input(|i| {
            i.events.iter().find_map(|e| {
                if let egui::Event::Screenshot { image, .. } = e {
                    Some(image.clone())
                } else {
                    None
                }
            })
        });
        if let Some(img) = shot {
            let (w, h) = (img.size[0], img.size[1]);
            let mut buf = Vec::with_capacity(w * h * 4);
            for px in &img.pixels {
                buf.extend_from_slice(&[px.r(), px.g(), px.b(), px.a()]);
            }
            let _ = image::save_buffer(&path, &buf, w as u32, h as u32, image::ColorType::Rgba8);
            self.screenshot_path = None;
            self.status_msg = Some("截图已保存".to_string());
        } else {
            ctx.send_viewport_cmd(egui::ViewportCommand::Screenshot);
        }
    }
}
