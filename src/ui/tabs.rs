use crate::app::{Act, BkysApp};

impl BkysApp {
    pub fn ui_tabs(&mut self, ui: &mut egui::Ui, acts: &mut Vec<Act>) {
        ui.horizontal(|ui| {
            egui::ScrollArea::horizontal()
                .id_salt("tabs_scroll")
                .show(ui, |ui| {
                    ui.horizontal(|ui| {
                        for i in 0..self.tabs.len() {
                            let title = self.tabs[i].title();
                            let selected = i == self.active;
                            let resp = ui.selectable_label(selected, format!(" {} ", title));
                            if resp.clicked() {
                                acts.push(Act::ActivateTab(i));
                            }
                            if resp.middle_clicked() {
                                acts.push(Act::CloseTab(i));
                            }
                            if ui
                                .add(egui::Button::new("×").frame(false).small())
                                .on_hover_text("关闭标签页 (Ctrl+W)")
                                .clicked()
                            {
                                acts.push(Act::CloseTab(i));
                            }
                        }
                    });
                });
            if ui
                .add(egui::Button::new("＋").frame(false))
                .on_hover_text("新建标签页 (Ctrl+T)")
                .clicked()
            {
                acts.push(Act::NewTab);
            }
        });
    }
}
