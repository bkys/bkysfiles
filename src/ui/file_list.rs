use crate::app::{Act, BkysApp};
use crate::fs;
use crate::model::{SortKey, ViewMode};
use egui_extras::{Column, TableBuilder};

impl BkysApp {
    pub fn ui_file_list(&mut self, ui: &mut egui::Ui, acts: &mut Vec<Act>) {
        let i = self.active;
        if let Some(err) = self.tabs[i].error.clone() {
            ui.centered_and_justified(|ui| {
                ui.label(egui::RichText::new(err).color(egui::Color32::from_rgb(190, 60, 60)));
            });
            return;
        }
        if let Some(s) = &self.search {
            let query = s.query.clone();
            let root = s.root.display().to_string();
            let count = s.shown;
            let finished = s.finished;
            ui.horizontal(|ui| {
                ui.label(egui::RichText::new(format!("搜索 \"{}\"", query)).strong());
                ui.label(egui::RichText::new(root).weak().size(12.0));
                ui.with_layout(egui::Layout::right_to_left(egui::Align::Center), |ui| {
                    if ui.button("退出搜索").clicked() {
                        acts.push(Act::ExitSearch);
                    }
                    ui.label(if finished {
                        format!("共 {} 项", count)
                    } else {
                        format!("搜索中… {} 项", count)
                    });
                });
            });
            ui.separator();
        }
        if self.tabs[i].visible.is_empty() {
            let text = if self.search.is_some() {
                if self.search.as_ref().map(|s| s.finished).unwrap_or(false) {
                    "未找到匹配项"
                } else {
                    "正在搜索…"
                }
            } else if self.tabs[i].filter.trim().is_empty() {
                "此文件夹为空"
            } else {
                "没有匹配的项目"
            };
            ui.centered_and_justified(|ui| {
                ui.label(egui::RichText::new(text).weak());
            });
            return;
        }
        match self.view {
            ViewMode::Details => self.ui_details(ui, acts),
            ViewMode::Icons => self.ui_icons(ui, acts),
            ViewMode::List => self.ui_list(ui, acts),
        }
    }

    fn ui_details(&mut self, ui: &mut egui::Ui, acts: &mut Vec<Act>) {
        let i = self.active;
        let ctx = ui.ctx().clone();
        let n = self.tabs[i].visible.len();
        let row_h = 24.0;
        let tab = &self.tabs[i];
        let icons = &mut self.icons;
        let sort = tab.sort;
        let asc = tab.ascending;
        let mut local: Vec<Act> = Vec::new();
        let mut header_sort: Option<SortKey> = None;

        TableBuilder::new(ui)
            .striped(true)
            .sense(egui::Sense::click())
            .cell_layout(egui::Layout::left_to_right(egui::Align::Center))
            .column(Column::remainder().at_least(160.0))
            .column(Column::exact(146.0))
            .column(Column::exact(104.0))
            .column(Column::exact(88.0))
            .header(24.0, |mut header| {
                let mut head = |ui: &mut egui::Ui, key: SortKey, label: &str| {
                    let arrow = if sort == key {
                        if asc {
                            " ▲"
                        } else {
                            " ▼"
                        }
                    } else {
                        ""
                    };
                    let text = format!("{}{}", label, arrow);
                    if ui
                        .add(
                            egui::Button::new(egui::RichText::new(text).size(13.0))
                                .frame(false),
                        )
                        .clicked()
                    {
                        header_sort = Some(key);
                    }
                };
                header.col(|ui| head(ui, SortKey::Name, "名称"));
                header.col(|ui| head(ui, SortKey::Modified, "修改日期"));
                header.col(|ui| head(ui, SortKey::Kind, "类型"));
                header.col(|ui| {
                    ui.with_layout(egui::Layout::right_to_left(egui::Align::Center), |ui| {
                        head(ui, SortKey::Size, "大小");
                    });
                });
            })
            .body(|body| {
                body.rows(row_h, n, |mut row| {
                    let k = row.index();
                    let idx = tab.visible[k];
                    let e = &tab.entries[idx];
                    let selected = tab.selection.contains(&e.path);
                    let modified = fs::format_time(e.modified);
                    let size = if e.is_dir {
                        "—".to_string()
                    } else {
                        fs::format_size(e.size)
                    };

                    row.col(|ui| {
                        fill_row_bg(ui, selected);
                        if let Some(tex) = icons.icon(&ctx, e.is_dir, &e.ext) {
                            ui.add(
                                egui::Image::new(egui::load::SizedTexture::new(
                                    tex.id(),
                                    egui::vec2(16.0, 16.0),
                                ))
                                .fit_to_exact_size(egui::vec2(16.0, 16.0)),
                            );
                        } else {
                            ui.add_space(16.0);
                        }
                        ui.add(
                            egui::Label::new(egui::RichText::new(e.name.as_str()).size(13.0))
                                .truncate(),
                        );
                    });
                    row.col(|ui| {
                        fill_row_bg(ui, selected);
                        ui.add(
                            egui::Label::new(
                                egui::RichText::new(modified).size(12.5).weak(),
                            )
                            .truncate(),
                        );
                    });
                    row.col(|ui| {
                        fill_row_bg(ui, selected);
                        ui.add(
                            egui::Label::new(
                                egui::RichText::new(e.kind.as_str()).size(12.5).weak(),
                            )
                                .truncate(),
                        );
                    });
                    row.col(|ui| {
                        fill_row_bg(ui, selected);
                        ui.with_layout(egui::Layout::right_to_left(egui::Align::Center), |ui| {
                            ui.add(
                                egui::Label::new(
                                    egui::RichText::new(size).size(12.5).weak(),
                                )
                                .truncate(),
                            );
                        });
                    });

                    let resp = row.response();
                    let (ctrl, shift) =
                        ctx.input(|inp| (inp.modifiers.ctrl, inp.modifiers.shift));
                    if resp.clicked() {
                        local.push(Act::Click {
                            idx,
                            ctrl,
                            shift,
                            double: false,
                        });
                    }
                    if resp.double_clicked() {
                        local.push(Act::Click {
                            idx,
                            ctrl: false,
                            shift: false,
                            double: true,
                        });
                    }
                    if resp.secondary_clicked() && !selected {
                        local.push(Act::SelectOnly(idx));
                    }
                    resp.context_menu(|ui| {
                        entry_menu(ui, idx, e.is_dir, &mut local);
                    });
                });
            });

        if let Some(k) = header_sort {
            acts.push(Act::SetSort(k));
        }
        acts.extend(local);
    }

    fn ui_icons(&mut self, ui: &mut egui::Ui, acts: &mut Vec<Act>) {
        let i = self.active;
        let ctx = ui.ctx().clone();
        let n = self.tabs[i].visible.len();
        let tab = &self.tabs[i];
        let icons = &mut self.icons;
        let thumbs = &mut self.thumbs;
        let cell_w = 108.0;
        let cell_h = 98.0;
        let cols = ((ui.available_width() / cell_w).floor() as usize).max(1);
        let rows = (n + cols - 1) / cols;
        let mut local: Vec<Act> = Vec::new();

        egui::ScrollArea::vertical()
            .auto_shrink([false, false])
            .show_rows(ui, cell_h, rows, |ui, range| {
                for r in range {
                    ui.horizontal(|ui| {
                        for c in 0..cols {
                            let k = r * cols + c;
                            if k >= n {
                                break;
                            }
                            let idx = tab.visible[k];
                            let e = &tab.entries[idx];
                            let selected = tab.selection.contains(&e.path);
                            let (rect, resp) =
                                ui.allocate_exact_size(egui::vec2(cell_w, cell_h), egui::Sense::click());

                            if selected {
                                ui.painter().rect_filled(
                                    rect.shrink(2.0),
                                    6.0,
                                    ui.visuals().selection.bg_fill.gamma_multiply(0.6),
                                );
                            } else if resp.hovered() {
                                ui.painter().rect_filled(
                                    rect.shrink(2.0),
                                    6.0,
                                    ui.visuals().widgets.hovered.weak_bg_fill,
                                );
                            }

                            let is_img = !e.is_dir
                                && e.size <= 20 * 1024 * 1024
                                && fs::is_image_ext(&e.ext);
                            let tex = if is_img {
                                thumbs
                                    .get(&ctx, &e.path, fs::stamp_time(e.modified))
                                    .or_else(|| icons.icon(&ctx, false, &e.ext))
                            } else {
                                icons.icon(&ctx, e.is_dir, &e.ext)
                            };
                            if let Some(tex) = tex {
                                let box_size = if is_img {
                                    egui::vec2(64.0, 64.0)
                                } else {
                                    egui::vec2(48.0, 48.0)
                                };
                                let src = egui::vec2(tex.size()[0] as f32, tex.size()[1] as f32);
                                let fit = if src.x > 0.0 && src.y > 0.0 {
                                    (box_size.x / src.x).min(box_size.y / src.y)
                                } else {
                                    1.0
                                };
                                let icon_rect = egui::Rect::from_center_size(
                                    rect.center_top() + egui::vec2(0.0, 36.0),
                                    src * fit,
                                );
                                ui.painter().image(
                                    tex.id(),
                                    icon_rect,
                                    egui::Rect::from_min_max(
                                        egui::pos2(0.0, 0.0),
                                        egui::pos2(1.0, 1.0),
                                    ),
                                    egui::Color32::WHITE,
                                );
                            }

                            let name = truncate_name(&e.name, 13);
                            ui.painter().text(
                                rect.center_bottom() - egui::vec2(0.0, 6.0),
                                egui::Align2::CENTER_BOTTOM,
                                name,
                                egui::FontId::proportional(12.0),
                                ui.visuals().text_color(),
                            );

                            let clicked = resp.clicked();
                            let double = resp.double_clicked();
                            let secondary = resp.secondary_clicked();
                            let (ctrl, shift) =
                                ctx.input(|inp| (inp.modifiers.ctrl, inp.modifiers.shift));
                            let resp = resp.on_hover_text(e.name.as_str());
                            if clicked {
                                local.push(Act::Click {
                                    idx,
                                    ctrl,
                                    shift,
                                    double: false,
                                });
                            }
                            if double {
                                local.push(Act::Click {
                                    idx,
                                    ctrl: false,
                                    shift: false,
                                    double: true,
                                });
                            }
                            if secondary && !selected {
                                local.push(Act::SelectOnly(idx));
                            }
                            resp.context_menu(|ui| {
                                entry_menu(ui, idx, e.is_dir, &mut local);
                            });
                        }
                    });
                }
            });

        acts.extend(local);
    }

    fn ui_list(&mut self, ui: &mut egui::Ui, acts: &mut Vec<Act>) {
        let i = self.active;
        let ctx = ui.ctx().clone();
        let n = self.tabs[i].visible.len();
        let tab = &self.tabs[i];
        let icons = &mut self.icons;
        let row_h = 22.0;
        let mut local: Vec<Act> = Vec::new();

        egui::ScrollArea::vertical()
            .auto_shrink([false, false])
            .show_rows(ui, row_h, n, |ui, range| {
                for k in range {
                    let idx = tab.visible[k];
                    let e = &tab.entries[idx];
                    let selected = tab.selection.contains(&e.path);
                    let row_width = ui.available_width();
                    let (rect, resp) =
                        ui.allocate_exact_size(egui::vec2(row_width, row_h), egui::Sense::click());

                    if selected {
                        ui.painter()
                            .rect_filled(rect, 0.0, ui.visuals().selection.bg_fill.gamma_multiply(0.6));
                    } else if resp.hovered() {
                        ui.painter()
                            .rect_filled(rect, 0.0, ui.visuals().widgets.hovered.weak_bg_fill);
                    }

                    if let Some(tex) = icons.icon(&ctx, e.is_dir, &e.ext) {
                        let icon_rect = egui::Rect::from_center_size(
                            egui::pos2(rect.left() + 14.0, rect.center().y),
                            egui::vec2(16.0, 16.0),
                        );
                        ui.painter().image(
                            tex.id(),
                            icon_rect,
                            egui::Rect::from_min_max(egui::pos2(0.0, 0.0), egui::pos2(1.0, 1.0)),
                            egui::Color32::WHITE,
                        );
                    }
                    ui.painter().text(
                        egui::pos2(rect.left() + 28.0, rect.center().y),
                        egui::Align2::LEFT_CENTER,
                        &e.name,
                        egui::FontId::proportional(13.0),
                        ui.visuals().text_color(),
                    );

                    let clicked = resp.clicked();
                    let double = resp.double_clicked();
                    let secondary = resp.secondary_clicked();
                    let (ctrl, shift) = ctx.input(|inp| (inp.modifiers.ctrl, inp.modifiers.shift));
                    if clicked {
                        local.push(Act::Click {
                            idx,
                            ctrl,
                            shift,
                            double: false,
                        });
                    }
                    if double {
                        local.push(Act::Click {
                            idx,
                            ctrl: false,
                            shift: false,
                            double: true,
                        });
                    }
                    if secondary && !selected {
                        local.push(Act::SelectOnly(idx));
                    }
                    resp.context_menu(|ui| {
                        entry_menu(ui, idx, e.is_dir, &mut local);
                    });
                }
            });

        acts.extend(local);
    }
}

fn fill_row_bg(ui: &mut egui::Ui, selected: bool) {
    let hovered = ui.rect_contains_pointer(ui.max_rect());
    let bg = if selected {
        ui.visuals().selection.bg_fill
    } else if hovered {
        ui.visuals().widgets.hovered.weak_bg_fill
    } else {
        return;
    };
    ui.painter().rect_filled(ui.max_rect(), 0.0, bg);
}

fn truncate_name(name: &str, max_chars: usize) -> String {
    if name.chars().count() <= max_chars {
        name.to_string()
    } else {
        let s: String = name.chars().take(max_chars.saturating_sub(1)).collect();
        format!("{}…", s)
    }
}

fn entry_menu(ui: &mut egui::Ui, idx: usize, is_dir: bool, acts: &mut Vec<Act>) {
    if ui.button("打开").clicked() {
        acts.push(Act::Open(idx));
        ui.close_menu();
    }
    if is_dir && ui.button("在新标签页中打开").clicked() {
        acts.push(Act::OpenNewTab(idx));
        ui.close_menu();
    }
    ui.separator();
    if ui.button("复制").clicked() {
        acts.push(Act::Copy);
        ui.close_menu();
    }
    if ui.button("剪切").clicked() {
        acts.push(Act::Cut);
        ui.close_menu();
    }
    if ui.button("删除").clicked() {
        acts.push(Act::Delete { permanent: false });
        ui.close_menu();
    }
    if ui.button("重命名").clicked() {
        acts.push(Act::Rename);
        ui.close_menu();
    }
    ui.separator();
    if ui.button("复制路径").clicked() {
        acts.push(Act::CopyPath);
        ui.close_menu();
    }
    if ui.button("打开方式…").clicked() {
        acts.push(Act::OpenWith(idx));
        ui.close_menu();
    }
    if ui.button("属性").clicked() {
        acts.push(Act::Properties);
        ui.close_menu();
    }
}
