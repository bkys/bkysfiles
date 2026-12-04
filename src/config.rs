use crate::model::{SortKey, ViewMode};
use serde::{Deserialize, Serialize};
use std::path::PathBuf;

#[derive(Clone, Serialize, Deserialize)]
#[serde(default)]
pub struct Config {
    pub favorites: Vec<PathBuf>,
    pub last_tabs: Vec<PathBuf>,
    pub active_tab: usize,
    pub view: ViewMode,
    pub show_preview: bool,
    pub sort: SortKey,
    pub ascending: bool,
    pub dark: bool,
}

impl Default for Config {
    fn default() -> Self {
        Self {
            favorites: Vec::new(),
            last_tabs: Vec::new(),
            active_tab: 0,
            view: ViewMode::Details,
            show_preview: false,
            sort: SortKey::Name,
            ascending: true,
            dark: false,
        }
    }
}

pub fn dir() -> PathBuf {
    std::env::var_os("APPDATA")
        .map(PathBuf::from)
        .unwrap_or_else(|| PathBuf::from("."))
        .join("bkysfiles")
}

pub fn load() -> Config {
    let path = dir().join("settings.json");
    std::fs::read_to_string(path)
        .ok()
        .and_then(|s| serde_json::from_str(&s).ok())
        .unwrap_or_default()
}

pub fn save(cfg: &Config) {
    let d = dir();
    let _ = std::fs::create_dir_all(&d);
    if let Ok(s) = serde_json::to_string_pretty(cfg) {
        let tmp = d.join("settings.json.tmp");
        if std::fs::write(&tmp, s).is_ok() {
            let _ = std::fs::rename(tmp, d.join("settings.json"));
        }
    }
}
