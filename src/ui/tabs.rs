use crate::app::{Act, BkysApp};
use crate::ui::theme::{self, Icon};

impl BkysApp {
    pub fn ui_tabs(&mut self, ui: &mut egui::Ui, acts: &mut Vec<Act>) {
        let p = theme::palette(self.dark);
        let n = self.tabs.len();
        let font = egui::FontId::proportional(12.5);
        let max_w = ((ui.available_width() - 40.0) / n.max(1) as f32).clamp(96.0, 210.0);
        ui.horizontal(|ui| {
            ui.spacing_mut().item_spacing.x = 2.0;
            for i in 0..n {
                let title = self.tabs[i].title();
                let tw = text_width(ui, &title, 12.5);
                let w = (tw + 50.0).clamp(96.0, max_w);
                let (rect, resp) = ui.allocate_exact_size(egui::vec2(w, 30.0), egui::Sense::click());
                let active = i == self.active;
                let rounding = egui::Rounding {
                    nw: 6.0,
                    ne: 6.0,
                    sw: 0.0,
                    se: 0.0,
                };
                if active {
                    ui.painter().rect_filled(rect, rounding, p.panel);
                    ui.painter().rect_filled(
                        egui::Rect::from_min_max(
                            egui::pos2(rect.left() + 8.0, rect.bottom() - 2.0),
                            egui::pos2(rect.right() - 8.0, rect.bottom()),
                        ),
                        1.0,
                        p.accent,
                    );
                } else if resp.hovered() {
                    ui.painter().rect_filled(rect, rounding, p.hover);
                }

                theme::paint_icon(
                    ui.painter(),
                    egui::Rect::from_center_size(
                        egui::pos2(rect.left() + 15.0, rect.center().y - 1.0),
                        egui::Vec2::splat(14.0),
                    ),
                    if active { p.accent } else { p.text_weak },
                    Icon::Folder,
                );
                let text_max = (w - 46.0).max(20.0);
                let label = truncate_to_width(ui, &title, text_max, 12.5);
                ui.painter().text(
                    egui::pos2(rect.left() + 25.0, rect.center().y - 1.0),
                    egui::Align2::LEFT_CENTER,
                    label,
                    font.clone(),
                    if active { p.text } else { p.text_mid },
                );

                let close_rect = egui::Rect::from_center_size(
                    egui::pos2(rect.right() - 15.0, rect.center().y - 1.0),
                    egui::Vec2::splat(18.0),
                );
                let show_close = active || resp.hovered();
                if show_close {
                    let cr = ui.interact(
                        close_rect,
                        ui.id().with(("tab_close", i)),
                        egui::Sense::click(),
                    );
                    if cr.hovered() {
                        ui.painter().circle_filled(close_rect.center(), 8.0, p.hover_strong);
                    }
                    theme::paint_icon(
                        ui.painter(),
                        close_rect.shrink(5.0),
                        p.text_mid,
                        Icon::Close,
                    );
                    if cr.clicked() {
                        acts.push(Act::CloseTab(i));
                        continue;
                    }
                }
                if resp.clicked() {
                    acts.push(Act::ActivateTab(i));
                }
                if resp.middle_clicked() {
                    acts.push(Act::CloseTab(i));
                }
                resp.on_hover_text(self.tabs[i].path.display().to_string());
            }

            let (r, resp) = ui.allocate_exact_size(egui::vec2(26.0, 26.0), egui::Sense::click());
            if resp.hovered() {
                ui.painter().rect_filled(r, 4.0, p.hover);
            }
            theme::paint_icon(
                ui.painter(),
                egui::Rect::from_center_size(r.center(), egui::Vec2::splat(14.0)),
                p.text_mid,
                Icon::Plus,
            );
            if resp.on_hover_text("新建标签页 (Ctrl+T)").clicked() {
                acts.push(Act::NewTab);
            }

            let rest = ui.available_rect_before_wrap();
            if rest.width() > 6.0 {
                let blank = ui.interact(rest, ui.id().with("tab_blank"), egui::Sense::click());
                if blank.double_clicked() {
                    acts.push(Act::NewTab);
                }
            }
        });
        let rect = ui.max_rect();
        ui.painter().hline(
            rect.x_range(),
            rect.bottom() - 0.5,
            egui::Stroke::new(1.0, p.divider),
        );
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
