use crate::app::BkysApp;
use crate::fs;

impl BkysApp {
    pub fn ui_preview(&mut self, ui: &mut egui::Ui) {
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
            ui.add_space(24.0);
            ui.centered_and_justified(|ui| {
                ui.label(egui::RichText::new("选择文件以预览").weak());
            });
            return;
        };

        ui.add_space(6.0);
        ui.horizontal(|ui| {
            if let Some(tex) = self.icons.icon(ui.ctx(), e.is_dir, &e.ext) {
                ui.add(
                    egui::Image::new(egui::load::SizedTexture::new(
                        tex.id(),
                        egui::vec2(24.0, 24.0),
                    ))
                    .fit_to_exact_size(egui::vec2(24.0, 24.0)),
                );
            }
            ui.add(
                egui::Label::new(egui::RichText::new(e.name.as_str()).strong()).truncate(),
            );
        });
        ui.add_space(4.0);
        ui.separator();

        if !e.is_dir {
            let content_h = (ui.available_height() - 140.0).max(100.0);
            if let Some(tex) = &self.preview.texture {
                let avail = ui.available_size();
                let (iw, ih) = self.preview.image_size.unwrap_or((1, 1));
                let iw = iw.max(1) as f32;
                let ih = ih.max(1) as f32;
                let max_w = avail.x.max(80.0);
                let max_h = content_h;
                let scale = 1.0f32.min(max_w / iw).min(max_h / ih);
                let size = egui::vec2(iw * scale, ih * scale);
                egui::ScrollArea::both()
                    .auto_shrink([false, false])
                    .max_height(max_h)
                    .show(ui, |ui| {
                        ui.add(egui::Image::new(egui::load::SizedTexture::new(
                            tex.id(),
                            size,
                        )));
                    });
                ui.separator();
            } else if let Some(text) = &self.preview.text {
                egui::ScrollArea::both()
                    .auto_shrink([false, false])
                    .max_height(content_h)
                    .show(ui, |ui| {
                        ui.add(
                            egui::Label::new(
                                egui::RichText::new(text).monospace().size(12.0),
                            )
                            .selectable(true)
                            .wrap(),
                        );
                    });
                ui.separator();
            } else if let Some(err) = &self.preview.error {
                ui.label(egui::RichText::new(err).weak());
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
            .map(|p| p.display().to_string())
            .unwrap_or_default();

        ui.add_space(4.0);
        egui::Grid::new("preview_meta")
            .num_columns(2)
            .spacing([10.0, 5.0])
            .show(ui, |ui| {
                ui.label(egui::RichText::new("类型").weak().size(12.0));
                ui.label(egui::RichText::new(e.kind.as_str()).size(12.0));
                ui.end_row();
                ui.label(egui::RichText::new("大小").weak().size(12.0));
                ui.label(egui::RichText::new(size_text).size(12.0));
                ui.end_row();
                ui.label(egui::RichText::new("修改时间").weak().size(12.0));
                ui.label(egui::RichText::new(modified).size(12.0));
                ui.end_row();
                ui.label(egui::RichText::new("位置").weak().size(12.0));
                ui.add(egui::Label::new(egui::RichText::new(location).size(12.0)).wrap());
                ui.end_row();
            });
    }
}
