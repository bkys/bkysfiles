use crate::app::{Act, BkysApp};
use crate::fs;
use std::path::PathBuf;

impl BkysApp {
    pub fn ui_sidebar(&mut self, ui: &mut egui::Ui, acts: &mut Vec<Act>) {
        let current = self.tabs[self.active].path.clone();
        egui::ScrollArea::vertical()
            .auto_shrink([false, false])
            .show(ui, |ui| {
                ui.add_space(4.0);
                section_title(ui, "快速访问");
                for kf in &self.known_folders {
                    let selected = current == kf.path;
                    if ui
                        .selectable_label(selected, format!("  {}", kf.label))
                        .on_hover_text(kf.path.display().to_string())
                        .clicked()
                    {
                        acts.push(Act::Navigate(kf.path.clone()));
                    }
                }

                ui.add_space(10.0);
                section_title(ui, "收藏");
                let favs = self.favorites.clone();
                if favs.is_empty() {
                    ui.add_space(2.0);
                    ui.label(
                        egui::RichText::new("  暂无收藏")
                            .size(12.0)
                            .color(ui.visuals().weak_text_color()),
                    );
                }
                for p in favs {
                    let name = p
                        .file_name()
                        .map(|s| s.to_string_lossy().to_string())
                        .unwrap_or_else(|| p.display().to_string());
                    let selected = current == p;
                    ui.horizontal(|ui| {
                        if ui
                            .selectable_label(selected, format!("  {}", name))
                            .on_hover_text(p.display().to_string())
                            .clicked()
                        {
                            acts.push(Act::Navigate(p.clone()));
                        }
                        if ui
                            .add(egui::Button::new("×").frame(false).small())
                            .on_hover_text("移出收藏")
                            .clicked()
                        {
                            acts.push(Act::RemoveFavorite(p.clone()));
                        }
                    });
                }
                if ui
                    .add(egui::Button::new("＋ 收藏当前目录").frame(false).small())
                    .clicked()
                {
                    acts.push(Act::AddFavorite(current.clone()));
                }

                ui.add_space(10.0);
                section_title(ui, "此电脑");
                for d in &self.drives {
                    let selected = current.to_string_lossy().starts_with(&d.root);
                    let label = format!("  {}", d.label);
                    let cap = if d.total > 0 {
                        format!(
                            "{}，可用 {} / 共 {}",
                            d.label,
                            fs::format_size(d.free),
                            fs::format_size(d.total)
                        )
                    } else {
                        d.label.clone()
                    };
                    if ui
                        .selectable_label(selected, label)
                        .on_hover_text(cap)
                        .clicked()
                    {
                        acts.push(Act::Navigate(PathBuf::from(&d.root)));
                    }
                }
            });
    }
}

fn section_title(ui: &mut egui::Ui, text: &str) {
    ui.add_space(2.0);
    ui.label(
        egui::RichText::new(text)
            .size(12.0)
            .strong()
            .color(ui.visuals().weak_text_color()),
    );
}
