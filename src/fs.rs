use crate::model::{Entry, SortKey};
use std::io;
use std::path::{Path, PathBuf};
use std::time::SystemTime;

pub fn read_entries(dir: &Path, sort: SortKey, ascending: bool) -> io::Result<Vec<Entry>> {
    let mut out = Vec::new();
    for item in std::fs::read_dir(dir)? {
        let Ok(item) = item else { continue };
        let path = item.path();
        let Ok(md) = item.metadata() else { continue };
        let name = item.file_name().to_string_lossy().to_string();
        let is_dir = md.is_dir();
        let ext = path
            .extension()
            .map(|e| e.to_string_lossy().to_ascii_lowercase())
            .unwrap_or_default();
        let kind = kind_of(is_dir, &ext);
        out.push(Entry {
            name,
            path,
            is_dir,
            size: if is_dir { 0 } else { md.len() },
            modified: md.modified().ok(),
            kind,
            ext,
        });
    }
    sort_entries(&mut out, sort, ascending);
    Ok(out)
}

pub fn sort_entries(entries: &mut [Entry], key: SortKey, ascending: bool) {
    entries.sort_by(|a, b| {
        let dir = b.is_dir.cmp(&a.is_dir);
        if dir != std::cmp::Ordering::Equal {
            return dir;
        }
        let ord = match key {
            SortKey::Name => name_cmp(&a.name, &b.name),
            SortKey::Modified => a.modified.cmp(&b.modified),
            SortKey::Kind => a
                .kind
                .cmp(&b.kind)
                .then_with(|| name_cmp(&a.name, &b.name)),
            SortKey::Size => a.size.cmp(&b.size).then_with(|| name_cmp(&a.name, &b.name)),
        };
        if ascending {
            ord
        } else {
            ord.reverse()
        }
    });
}

fn name_cmp(a: &str, b: &str) -> std::cmp::Ordering {
    a.to_lowercase().cmp(&b.to_lowercase())
}

pub fn kind_of(is_dir: bool, ext: &str) -> String {
    if is_dir {
        return "文件夹".to_string();
    }
    match ext {
        "exe" => "应用程序".to_string(),
        "lnk" => "快捷方式".to_string(),
        "txt" => "文本文档".to_string(),
        "md" => "Markdown 文档".to_string(),
        "pdf" => "PDF 文档".to_string(),
        "doc" | "docx" => "Word 文档".to_string(),
        "xls" | "xlsx" | "csv" => "Excel 表格".to_string(),
        "ppt" | "pptx" => "PowerPoint 演示文稿".to_string(),
        "zip" | "rar" | "7z" | "tar" | "gz" => "压缩文件".to_string(),
        "png" | "jpg" | "jpeg" | "gif" | "bmp" | "webp" | "ico" => "图片".to_string(),
        "mp3" | "wav" | "flac" | "aac" | "m4a" => "音频".to_string(),
        "mp4" | "mkv" | "avi" | "mov" | "wmv" => "视频".to_string(),
        "rs" => "Rust 源文件".to_string(),
        "js" => "JavaScript 文件".to_string(),
        "ts" => "TypeScript 文件".to_string(),
        "html" | "htm" => "HTML 文档".to_string(),
        "json" => "JSON 文件".to_string(),
        "dll" => "应用程序扩展".to_string(),
        "" => "文件".to_string(),
        _ => format!("{} 文件", ext.to_uppercase()),
    }
}

pub fn format_size(bytes: u64) -> String {
    const UNITS: [&str; 5] = ["B", "KB", "MB", "GB", "TB"];
    let mut v = bytes as f64;
    let mut i = 0;
    while v >= 1024.0 && i < UNITS.len() - 1 {
        v /= 1024.0;
        i += 1;
    }
    if i == 0 {
        format!("{} B", bytes)
    } else {
        format!("{:.1} {}", v, UNITS[i])
    }
}

pub fn format_time(t: Option<SystemTime>) -> String {
    match t {
        Some(t) => {
            let dt: chrono::DateTime<chrono::Local> = t.into();
            dt.format("%Y-%m-%d %H:%M").to_string()
        }
        None => String::new(),
    }
}

pub fn unique_child(dir: &Path, name: &str) -> PathBuf {
    let candidate = dir.join(name);
    if !candidate.exists() {
        return candidate;
    }
    let p = Path::new(name);
    let stem = p
        .file_stem()
        .map(|s| s.to_string_lossy().to_string())
        .unwrap_or_else(|| name.to_string());
    let ext = p
        .extension()
        .map(|e| format!(".{}", e.to_string_lossy()))
        .unwrap_or_default();
    for n in 1..1000 {
        let suffix = if n == 1 {
            " - 副本".to_string()
        } else {
            format!(" - 副本 ({})", n)
        };
        let c = dir.join(format!("{}{}{}", stem, suffix, ext));
        if !c.exists() {
            return c;
        }
    }
    dir.join(format!("{}-{}{}", stem, std::process::id(), ext))
}

pub fn copy_item(src: &Path, dst: &Path) -> io::Result<()> {
    if src.is_dir() {
        std::fs::create_dir_all(dst)?;
        for item in std::fs::read_dir(src)? {
            let item = item?;
            copy_item(&item.path(), &dst.join(item.file_name()))?;
        }
        Ok(())
    } else {
        if let Some(parent) = dst.parent() {
            let _ = std::fs::create_dir_all(parent);
        }
        std::fs::copy(src, dst).map(|_| ())
    }
}

pub fn move_item(src: &Path, dst: &Path) -> io::Result<()> {
    match std::fs::rename(src, dst) {
        Ok(()) => Ok(()),
        Err(_) => {
            copy_item(src, dst)?;
            remove_item(src)
        }
    }
}

pub fn remove_item(path: &Path) -> io::Result<()> {
    if path.is_dir() {
        std::fs::remove_dir_all(path)
    } else {
        std::fs::remove_file(path)
    }
}

pub fn search_recursive(
    dir: &Path,
    lower_query: &str,
    out: &mut Vec<Entry>,
    cancel: &std::sync::atomic::AtomicBool,
    limit: usize,
) {
    use std::sync::atomic::Ordering;
    if cancel.load(Ordering::Relaxed) || out.len() >= limit {
        return;
    }
    let Ok(read) = std::fs::read_dir(dir) else {
        return;
    };
    for item in read.flatten() {
        if cancel.load(Ordering::Relaxed) || out.len() >= limit {
            return;
        }
        let path = item.path();
        let Ok(md) = item.metadata() else { continue };
        let name = item.file_name().to_string_lossy().to_string();
        let is_dir = md.is_dir();
        if name.to_lowercase().contains(lower_query) {
            let ext = path
                .extension()
                .map(|e| e.to_string_lossy().to_ascii_lowercase())
                .unwrap_or_default();
            out.push(Entry {
                kind: kind_of(is_dir, &ext),
                name,
                path: path.clone(),
                is_dir,
                size: if is_dir { 0 } else { md.len() },
                modified: md.modified().ok(),
                ext,
            });
        }
        if is_dir {
            let is_link = item.file_type().map(|t| t.is_symlink()).unwrap_or(false);
            if !is_link {
                search_recursive(&path, lower_query, out, cancel, limit);
            }
        }
    }
}

pub fn is_text_ext(ext: &str) -> bool {
    matches!(
        ext,
        "txt" | "md" | "rs" | "toml" | "json" | "js" | "ts" | "css" | "html" | "htm" | "xml"
            | "yaml" | "yml" | "ini" | "log" | "csv" | "py" | "c" | "h" | "cpp" | "hpp" | "java"
            | "go" | "sh" | "bat" | "ps1" | "sql" | "conf" | "cfg"
    )
}

pub fn is_image_ext(ext: &str) -> bool {
    matches!(ext, "png" | "jpg" | "jpeg" | "gif" | "bmp" | "webp" | "ico")
}

pub fn stamp_time(t: Option<SystemTime>) -> u64 {
    t.and_then(|t| t.duration_since(std::time::UNIX_EPOCH).ok())
        .map(|d| d.as_secs())
        .unwrap_or(0)
}
