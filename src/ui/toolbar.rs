use crate::app::{Act, BkysApp};
use crate::model::ViewMode;
use std::path::PathBuf;

impl BkysApp {
    pub fn ui_toolbar(&mut self, ui: &mut egui::Ui, acts: &mut Vec<Act>) {
        let i = self.active;
        let (can_back, can_fwd, can_up) = {
            let t = &self.tabs[i];
            (
                t.hist_pos > 0,
                t.hist_pos + 1 < t.history.len(),
                t.path.parent().is_some(),
            )
        };
        let btn = |ui: &mut egui::Ui, text: &str, enabled: bool, tip: &str| -> bool {
            ui.add_enabled(
                enabled,
                egui::Button::new(egui::RichText::new(text).size(15.0)).min_size(egui::vec2(30.0, 25.0)),
            )
            .on_hover_text(tip)
            .clicked()
        };

        ui.horizontal(|ui| {
            if btn(ui, "←", can_back, "后退 (Alt+←)") {
                acts.push(Act::Back);
            }
            if btn(ui, "→", can_fwd, "前进 (Alt+→)") {
                acts.push(Act::Forward);
            }
            if btn(ui, "↑", can_up, "上一级 (Backspace)") {
                acts.push(Act::Up);
            }
            if btn(ui, "刷新", true, "刷新 (F5)") {
                acts.push(Act::Refresh);
            }
            let searching = self.search.is_some();
            if btn(
                ui,
                "搜",
                true,
                if searching {
                    "退出搜索结果"
                } else {
                    "递归搜索子文件夹（使用右侧筛选框关键字，Ctrl+Shift+F）"
                },
            ) {
                if searching {
                    acts.push(Act::ExitSearch);
                } else {
                    acts.push(Act::StartSearch);
                }
            }

            let path_w = (ui.available_width() - 360.0).max(140.0);
            let resp = ui.add_sized(
                [path_w, 25.0],
                egui::TextEdit::singleline(&mut self.path_edit).hint_text("输入路径后回车"),
            );
            if resp.has_focus() && ui.input(|inp| inp.key_pressed(egui::Key::Enter)) {
                let p = self.path_edit.trim().to_string();
                if !p.is_empty() {
                    acts.push(Act::Navigate(PathBuf::from(p)));
                }
            }

            let filter_resp = ui.add_sized(
                [150.0, 25.0],
                egui::TextEdit::singleline(&mut self.tabs[i].filter).hint_text("筛选当前文件夹"),
            );
            if filter_resp.changed() {
                self.tabs[i].rebuild_visible();
            }
            if self.filter_focus {
                filter_resp.request_focus();
                self.filter_focus = false;
            }

            egui::ComboBox::from_id_salt("view_mode")
                .width(88.0)
                .selected_text(self.view.label())
                .show_ui(ui, |ui| {
                    for v in [ViewMode::Details, ViewMode::Icons, ViewMode::List] {
                        if ui.selectable_label(self.view == v, v.label()).clicked() {
                            acts.push(Act::SetView(v));
                            ui.close_menu();
                        }
                    }
                });

            ui.menu_button("···", |ui| {
                if ui
                    .button(if self.show_preview {
                        "隐藏预览面板"
                    } else {
                        "显示预览面板"
                    })
                    .clicked()
                {
                    acts.push(Act::TogglePreview);
                    ui.close_menu();
                }
                if ui
                    .button(if self.dark { "浅色模式" } else { "深色模式" })
                    .clicked()
                {
                    acts.push(Act::ToggleDark);
                    ui.close_menu();
                }
                ui.separator();
                if ui.button("递归搜索子文件夹").clicked() {
                    acts.push(Act::StartSearch);
                    ui.close_menu();
                }
                if ui.button("新建文件夹").clicked() {
                    acts.push(Act::NewFolder);
                    ui.close_menu();
                }
                if ui.button("刷新").clicked() {
                    acts.push(Act::Refresh);
                    ui.close_menu();
                }
                ui.separator();
                if ui.button("关于 bkysfiles").clicked() {
                    acts.push(Act::About);
                    ui.close_menu();
                }
            });
        });
    }
}
