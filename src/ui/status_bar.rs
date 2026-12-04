use crate::app::BkysApp;
use crate::fs;
use crate::ui::theme;

impl BkysApp {
    pub fn ui_status(&mut self, ui: &mut egui::Ui) {
        let p = theme::palette(self.dark);
        let (count, sel_count) = {
            let t = &self.tabs[self.active];
            (t.entries.len(), t.selection.len())
        };
        let rect = ui.max_rect();
        ui.painter().hline(
            rect.x_range(),
            rect.top() + 0.5,
            egui::Stroke::new(1.0_f32, p.divider),
        );
        ui.horizontal(|ui| {
            ui.spacing_mut().item_spacing.x = 8.0;
            ui.label(
                egui::RichText::new(format!("{} 个项目", count))
                    .size(11.5)
                    .color(p.text_weak),
            );
            if sel_count > 0 {
                ui.label(
                    egui::RichText::new(format!("已选择 {} 项", sel_count))
                        .size(11.5)
                        .color(p.accent),
                );
            }
            if let Some(msg) = &self.status_msg {
                ui.label(
                    egui::RichText::new(format!("·  {}", msg))
                        .size(11.5)
                        .color(p.text_weak),
                );
            }
            ui.with_layout(egui::Layout::right_to_left(egui::Align::Center), |ui| {
                if let Some((free, total)) = self.disk_info {
                    if total > 0 {
                        ui.label(
                            egui::RichText::new(format!(
                                "可用 {} / 共 {}",
                                fs::format_size(free),
                                fs::format_size(total)
                            ))
                            .size(11.5)
                            .color(p.text_weak),
                        );
                    }
                }
                if self.op_rx.is_some() {
                    ui.spinner();
                }
            });
        });
    }
}
