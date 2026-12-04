use serde::{Deserialize, Serialize};
use std::collections::HashSet;
use std::path::PathBuf;
use std::time::SystemTime;

#[derive(Clone, Copy, PartialEq, Eq, Debug, Serialize, Deserialize)]
pub enum ViewMode {
    Details,
    Icons,
    List,
}

impl ViewMode {
    pub fn label(self) -> &'static str {
        match self {
            ViewMode::Details => "详细信息",
            ViewMode::Icons => "大图标",
            ViewMode::List => "列表",
        }
    }
}

#[derive(Clone, Copy, PartialEq, Eq, Debug, Default, Serialize, Deserialize)]
pub enum SortKey {
    #[default]
    Name,
    Modified,
    Kind,
    Size,
}

#[derive(Clone, Debug)]
pub struct Entry {
    pub name: String,
    pub path: PathBuf,
    pub is_dir: bool,
    pub size: u64,
    pub modified: Option<SystemTime>,
    pub kind: String,
    pub ext: String,
}

pub struct Tab {
    pub path: PathBuf,
    pub entries: Vec<Entry>,
    pub visible: Vec<usize>,
    pub history: Vec<PathBuf>,
    pub hist_pos: usize,
    pub selection: HashSet<PathBuf>,
    pub anchor: Option<usize>,
    pub filter: String,
    pub sort: SortKey,
    pub ascending: bool,
    pub error: Option<String>,
}

impl Tab {
    pub fn new(path: PathBuf, sort: SortKey, ascending: bool) -> Self {
        Self {
            history: vec![path.clone()],
            path,
            entries: Vec::new(),
            visible: Vec::new(),
            hist_pos: 0,
            selection: HashSet::new(),
            anchor: None,
            filter: String::new(),
            sort,
            ascending,
            error: None,
        }
    }

    pub fn rebuild_visible(&mut self) {
        let q = self.filter.trim().to_lowercase();
        self.visible = if q.is_empty() {
            (0..self.entries.len()).collect()
        } else {
            self.entries
                .iter()
                .enumerate()
                .filter(|(_, e)| e.name.to_lowercase().contains(&q))
                .map(|(i, _)| i)
                .collect()
        };
    }

    pub fn title(&self) -> String {
        if let Some(name) = self.path.file_name() {
            let s = name.to_string_lossy().to_string();
            if !s.is_empty() {
                return s;
            }
        }
        let s = self.path.display().to_string();
        if s.is_empty() {
            "此电脑".to_string()
        } else {
            s
        }
    }

    pub fn selected_entries(&self) -> Vec<&Entry> {
        self.entries
            .iter()
            .filter(|e| self.selection.contains(&e.path))
            .collect()
    }
}
