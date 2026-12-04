use crate::app::BkysApp;
use crate::fs;
use crate::ui::theme::{self, Icon};

impl BkysApp {
    pub fn ui_preview(&mut self, ui: &mut egui::Ui) {
        let p = theme::palette(self.dark);
        let panel_left = ui.max_rect().left() - 12.0;
        ui.painter().vline(
            panel_left + 0.5,
            ui.max_rect().y_range(),
            egui::Stroke::new(1.0_f32, p.divider),
        );
        self.ensure_preview(ui.ctx());
        let entry = {
            let t = &self.tabs[self.active];
            let sel: Vec<_> = t.selected_entries().into_iter().cloned().collect();
            if sel.len() == 1 {
                Some(sel[0].clone())
            } else {
                None
            }
        };
        let Some(e) = entry else {
            ui.horizontal(|ui| {
                ui.label(
                    egui::RichText::new("预览")
                        .size(12.5)
                        .color(p.text_mid),
                );
            });
            ui.add_space(6.0);
            ui.painter().hline(
                ui.max_rect().x_range(),
                ui.cursor().top(),
                egui::Stroke::new(1.0_f32, p.divider),
            );
            let avail = ui.available_rect_before_wrap();
            let center = egui::pos2(avail.center().x, avail.top() + avail.height() * 0.32);
            theme::paint_icon(
                ui.painter(),
                egui::Rect::from_center_size(center, egui::Vec2::splat(34.0)),
                p.disabled,
                Icon::Preview,
            );
            ui.add_space(avail.height() * 0.32 + 44.0);
            ui.vertical_centered(|ui| {
                ui.label(
                    egui::RichText::new("选择文件以预览")
                        .size(12.0)
                        .color(p.text_weak),
                );
            });
            return;
        };

        ui.horizontal(|ui| {
            ui.label(
                egui::RichText::new("预览")
                    .size(12.5)
                    .color(p.text_mid),
            );
            ui.with_layout(egui::Layout::right_to_left(egui::Align::Center), |ui| {
                if let Some(tex) = self.icons.icon(ui.ctx(), e.is_dir, &e.ext) {
                    ui.add(
                        egui::Image::new(egui::load::SizedTexture::new(
                            tex.id(),
                            egui::vec2(16.0, 16.0),
                        ))
                        .fit_to_exact_size(egui::vec2(16.0, 16.0)),
                    );
                }
            });
        });
        ui.add_space(6.0);
        ui.label(
            egui::RichText::new(e.name.as_str())
                .size(13.5)
                .color(p.text),
        );
        ui.add_space(2.0);
        ui.label(
            egui::RichText::new(
                e.path
                    .parent()
                    .map(|x| x.display().to_string())
                    .unwrap_or_default(),
            )
            .size(11.0)
            .color(p.text_weak),
        );
        ui.add_space(8.0);
        ui.painter().hline(
            ui.max_rect().x_range(),
            ui.cursor().top(),
            egui::Stroke::new(1.0_f32, p.divider),
        );
        ui.add_space(8.0);

        if !e.is_dir {
            let content_h = (ui.available_height() - 150.0).max(90.0);
            if let Some(tex) = &self.preview.texture {
                let (iw, ih) = self.preview.image_size.unwrap_or((1, 1));
                let iw = iw.max(1) as f32;
                let ih = ih.max(1) as f32;
                let max_w = ui.available_width().max(80.0);
                let scale = 1.0f32.min(max_w / iw).min(content_h / ih);
                let size = egui::vec2(iw * scale, ih * scale);
                let card = egui::vec2(max_w, content_h);
                let (rect, _) = ui.allocate_exact_size(card, egui::Sense::hover());
                ui.painter()
                    .rect_filled(rect, 4.0, p.header);
                let img_rect = egui::Rect::from_center_size(rect.center(), size);
                ui.painter().image(
                    tex.id(),
                    img_rect,
                    egui::Rect::from_min_max(egui::pos2(0.0, 0.0), egui::pos2(1.0, 1.0)),
                    egui::Color32::WHITE,
                );
                ui.add_space(10.0);
            } else if let Some(text) = &self.preview.text {
                egui::Frame::none()
                    .fill(p.header)
                    .rounding(4.0)
                    .inner_margin(8.0)
                    .show(ui, |ui| {
                        egui::ScrollArea::both()
                            .auto_shrink([false, false])
                            .max_height(content_h)
                            .show(ui, |ui| {
                                ui.add(
                                    egui::Label::new(
                                        egui::RichText::new(text.as_str())
                                            .monospace()
                                            .size(11.5)
                                            .color(p.text_mid),
                                    )
                                    .selectable(true)
                                    .wrap(),
                                );
                            });
                    });
                ui.add_space(10.0);
            } else if let Some(err) = &self.preview.error {
                ui.label(
                    egui::RichText::new(err)
                        .size(11.5)
                        .color(p.text_weak),
                );
                ui.add_space(6.0);
            }
        }

        let size_text = if e.is_dir {
            "—".to_string()
        } else {
            fs::format_size(e.size)
        };
        let modified = fs::format_time(e.modified);
        let location = e
            .path
            .parent()
            .map(|x| x.display().to_string())
            .unwrap_or_default();

        egui::Grid::new("preview_meta")
            .num_columns(2)
            .spacing([12.0, 6.0])
            .show(ui, |ui| {
                let label = |ui: &mut egui::Ui, s: &str| {
                    ui.label(
                        egui::RichText::new(s)
                            .size(11.5)
                            .color(p.text_weak),
                    );
                };
                label(ui, "类型");
                ui.label(
                    egui::RichText::new(e.kind.as_str())
                        .size(11.5)
                        .color(p.text_mid),
                );
                ui.end_row();
                label(ui, "大小");
                ui.label(egui::RichText::new(size_text).size(11.5).color(p.text_mid));
                ui.end_row();
                label(ui, "修改时间");
                ui.label(
                    egui::RichText::new(modified)
                        .size(11.5)
                        .color(p.text_mid),
                );
                ui.end_row();
                label(ui, "位置");
                ui.add(
                    egui::Label::new(
                        egui::RichText::new(location)
                            .size(11.5)
                            .color(p.text_mid),
                    )
                    .wrap(),
                );
                ui.end_row();
            });
    }
}
