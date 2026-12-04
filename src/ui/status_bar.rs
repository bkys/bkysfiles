use crate::app::BkysApp;
use crate::fs;

impl BkysApp {
    pub fn ui_status(&mut self, ui: &mut egui::Ui) {
        let (count, sel_count) = {
            let t = &self.tabs[self.active];
            (t.entries.len(), t.selection.len())
        };
        ui.horizontal(|ui| {
            ui.label(format!("{} 个项目", count));
            if sel_count > 0 {
                ui.separator();
                ui.label(format!("已选择 {} 项", sel_count));
            }
            if let Some(msg) = &self.status_msg {
                ui.separator();
                ui.label(egui::RichText::new(msg).size(12.0));
            }
            ui.with_layout(egui::Layout::right_to_left(egui::Align::Center), |ui| {
                if let Some((free, total)) = self.disk_info {
                    if total > 0 {
                        ui.label(format!(
                            "可用 {} / 共 {}",
                            fs::format_size(free),
                            fs::format_size(total)
                        ));
                    }
                }
                if self.op_rx.is_some() {
                    ui.spinner();
                }
            });
        });
    }
}
