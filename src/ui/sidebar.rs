use crate::app::{Act, BkysApp};
use crate::fs;
use crate::ui::theme::{self, Icon, Palette};
use std::path::PathBuf;

impl BkysApp {
    pub fn ui_sidebar(&mut self, ui: &mut egui::Ui, acts: &mut Vec<Act>) {
        let p = theme::palette(self.dark);
        let current = self.tabs[self.active].path.clone();
        egui::ScrollArea::vertical()
            .auto_shrink([false, false])
            .show(ui, |ui| {
                ui.spacing_mut().item_spacing = egui::vec2(0.0, 1.0);
                ui.add_space(2.0);
                section(ui, p, "快速访问", None, acts);
                let folders = self.known_folders.clone();
                for kf in folders {
                    let tex = self.icons.icon_for_path(ui.ctx(), &kf.path, true);
                    let selected = current == kf.path;
                    if sidebar_item(
                        ui,
                        p,
                        &kf.label,
                        tex,
                        selected,
                        Some(&kf.path.display().to_string()),
                    )
                    .clicked()
                    {
                        acts.push(Act::Navigate(kf.path.clone()));
                    }
                }

                ui.add_space(10.0);
                section(ui, p, "收藏", Some(current.clone()), acts);
                let favs = self.favorites.clone();
                if favs.is_empty() {
                    ui.add_space(2.0);
                    ui.horizontal(|ui| {
                        ui.add_space(10.0);
                        ui.label(
                            egui::RichText::new("暂无收藏")
                                .size(11.5)
                                .color(p.text_weak),
                        );
                    });
                }
                for f in favs {
                    let name = f
                        .file_name()
                        .map(|s| s.to_string_lossy().to_string())
                        .unwrap_or_else(|| f.display().to_string());
                    let tex = self.icons.icon_for_path(ui.ctx(), &f, true);
                    let selected = current == f;
                    let resp = sidebar_item(ui, p, &name, tex, selected, Some(&f.display().to_string()));
                    if resp.clicked() {
                        acts.push(Act::Navigate(f.clone()));
                    }
                    resp.context_menu(|ui| {
                        if ui.button("打开").clicked() {
                            acts.push(Act::Navigate(f.clone()));
                            ui.close_menu();
                        }
                        if ui.button("移出收藏").clicked() {
                            acts.push(Act::RemoveFavorite(f.clone()));
                            ui.close_menu();
                        }
                    });
                }
                if sidebar_item(ui, p, "收藏当前目录", None, false, None).clicked() {
                    acts.push(Act::AddFavorite(current.clone()));
                }

                ui.add_space(10.0);
                section(ui, p, "此电脑", None, acts);
                let drives = self.drives.clone();
                for d in drives {
                    let root = PathBuf::from(&d.root);
                    let tex = self.icons.icon_for_path(ui.ctx(), &root, true);
                    let selected = current.to_string_lossy().starts_with(&d.root);
                    let cap = if d.total > 0 {
                        format!(
                            "{}：可用 {} / 共 {}",
                            d.root,
                            fs::format_size(d.free),
                            fs::format_size(d.total)
                        )
                    } else {
                        d.root.clone()
                    };
                    if sidebar_item(ui, p, &d.label, tex, selected, Some(&cap)).clicked() {
                        acts.push(Act::Navigate(root));
                    }
                }
                ui.add_space(8.0);
            });
        let rect = ui.max_rect();
        ui.painter().vline(
            rect.right() - 0.5,
            rect.y_range(),
            egui::Stroke::new(1.0, p.divider),
        );
    }
}

fn section(
    ui: &mut egui::Ui,
    p: Palette,
    text: &str,
    add_path: Option<PathBuf>,
    acts: &mut Vec<Act>,
) {
    ui.add_space(4.0);
    ui.horizontal(|ui| {
        ui.add_space(10.0);
        ui.label(
            egui::RichText::new(text)
                .size(11.5)
                .color(p.text_weak),
        );
        if let Some(path) = add_path {
            ui.with_layout(egui::Layout::right_to_left(egui::Align::Center), |ui| {
                if ui
                    .add(
                        egui::Button::new(
                            egui::RichText::new("＋").size(12.0).color(p.text_mid),
                        )
                        .frame(false),
                    )
                    .on_hover_text("收藏当前文件夹")
                    .clicked()
                {
                    acts.push(Act::AddFavorite(path.clone()));
                }
            });
        }
    });
    ui.add_space(2.0);
}

fn sidebar_item(
    ui: &mut egui::Ui,
    p: Palette,
    label: &str,
    icon: Option<egui::TextureHandle>,
    selected: bool,
    tip: Option<&String>,
) -> egui::Response {
    let (rect, resp) = ui.allocate_exact_size(
        egui::vec2(ui.available_width(), 30.0),
        egui::Sense::click(),
    );
    if selected {
        ui.painter().rect_filled(rect, 5.0, p.selected);
    } else if resp.hovered() {
        ui.painter().rect_filled(rect, 5.0, p.hover);
    }
    let icon_rect = egui::Rect::from_center_size(
        egui::pos2(rect.left() + 17.0, rect.center().y),
        egui::Vec2::splat(16.0),
    );
    if let Some(tex) = icon {
        ui.painter().image(
            tex.id(),
            icon_rect,
            egui::Rect::from_min_max(egui::pos2(0.0, 0.0), egui::pos2(1.0, 1.0)),
            egui::Color32::WHITE,
        );
    } else {
        theme::paint_icon(
            ui.painter(),
            icon_rect,
            if selected { p.accent } else { p.text_mid },
            Icon::Folder,
        );
    }
    let text_color = if selected { p.accent } else { p.text_mid };
    let max_w = (rect.width() - 40.0).max(20.0);
    let text = truncate_to_width(ui, label, max_w, 12.5);
    ui.painter().text(
        egui::pos2(rect.left() + 31.0, rect.center().y),
        egui::Align2::LEFT_CENTER,
        text,
        egui::FontId::proportional(12.5),
        text_color,
    );
    if let Some(t) = tip {
        resp.on_hover_text(t)
    } else {
        resp
    }
}

fn text_width(ui: &egui::Ui, text: &str, size: f32) -> f32 {
    let font = egui::FontId::proportional(size);
    ui.fonts(|f| {
        f.layout_no_wrap(text.to_string(), font, egui::Color32::WHITE)
            .size()
            .x
    })
}

fn truncate_to_width(ui: &egui::Ui, text: &str, max_w: f32, size: f32) -> String {
    if text_width(ui, text, size) <= max_w {
        return text.to_string();
    }
    let mut s = String::new();
    for ch in text.chars() {
        let mut candidate = s.clone();
        candidate.push(ch);
        candidate.push('…');
        if text_width(ui, &candidate, size) > max_w {
            break;
        }
        s.push(ch);
    }
    s.push('…');
    s
}
