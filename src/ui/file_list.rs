use crate::app::{Act, BkysApp};
use crate::fs;
use crate::model::{SortKey, ViewMode};
use crate::ui::theme;

impl BkysApp {
    pub fn ui_file_list(&mut self, ui: &mut egui::Ui, acts: &mut Vec<Act>) {
        let p = theme::palette(self.dark);
        let i = self.active;
        if let Some(err) = self.tabs[i].error.clone() {
            ui.centered_and_justified(|ui| {
                ui.label(egui::RichText::new(err).size(12.5).color(egui::Color32::from_rgb(210, 70, 70)));
            });
            return;
        }
        if let Some(s) = &self.search {
            let query = s.query.clone();
            let root = s.root.display().to_string();
            let count = s.shown;
            let finished = s.finished;
            egui::Frame::none()
                .fill(p.header)
                .inner_margin(egui::Margin::symmetric(12.0, 5.0))
                .show(ui, |ui| {
                    ui.horizontal(|ui| {
                        ui.label(
                            egui::RichText::new(format!("搜索 “{}”", query))
                                .size(12.5)
                                .color(p.accent),
                        );
                        ui.label(
                            egui::RichText::new(root)
                                .size(11.0)
                                .color(p.text_weak),
                        );
                        ui.with_layout(egui::Layout::right_to_left(egui::Align::Center), |ui| {
                            if ui
                                .add(
                                    egui::Button::new(
                                        egui::RichText::new("退出搜索")
                                            .size(11.5)
                                            .color(p.text_mid),
                                    )
                                    .frame(false),
                                )
                                .clicked()
                            {
                                acts.push(Act::ExitSearch);
                            }
                            ui.label(
                                egui::RichText::new(if finished {
                                    format!("共 {} 项", count)
                                } else {
                                    format!("搜索中… {} 项", count)
                                })
                                .size(11.5)
                                .color(p.text_weak),
                            );
                        });
                    });
                });
            ui.painter().hline(
                ui.max_rect().x_range(),
                ui.cursor().top(),
                egui::Stroke::new(1.0_f32, p.divider),
            );
        }
        let area = ui.available_rect_before_wrap();
        if area.height() > 4.0 {
            let bg = ui.interact(area, ui.id().with("list_bg"), egui::Sense::click());
            bg.context_menu(|ui| {
                if ui.button("新建文件夹").clicked() {
                    acts.push(Act::NewFolder);
                    ui.close_menu();
                }
                if ui.button("粘贴").clicked() {
                    acts.push(Act::Paste);
                    ui.close_menu();
                }
                ui.separator();
                if ui.button("刷新").clicked() {
                    acts.push(Act::Refresh);
                    ui.close_menu();
                }
                ui.menu_button("查看", |ui| {
                    for (view, label) in [
                        (ViewMode::Details, "详细信息"),
                        (ViewMode::Icons, "大图标"),
                        (ViewMode::List, "列表"),
                    ] {
                        if ui
                            .selectable_label(self.view == view, label)
                            .clicked()
                        {
                            acts.push(Act::SetView(view));
                            ui.close_menu();
                        }
                    }
                });
                ui.menu_button("排序方式", |ui| {
                    for (key, label) in [
                        (SortKey::Name, "名称"),
                        (SortKey::Modified, "修改日期"),
                        (SortKey::Kind, "类型"),
                        (SortKey::Size, "大小"),
                    ] {
                        let t = &self.tabs[self.active];
                        if ui.selectable_label(t.sort == key, label).clicked() {
                            acts.push(Act::SetSort(key));
                            ui.close_menu();
                        }
                    }
                });
            });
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
                ui.label(egui::RichText::new(text).size(12.5).color(p.text_weak));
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
        let p = theme::palette(self.dark);
        let i = self.active;
        let ctx = ui.ctx().clone();
        let n = self.tabs[i].visible.len();
        let row_h = 30.0;
        let tab = &self.tabs[i];
        let icons = &mut self.icons;
        let sort = tab.sort;
        let asc = tab.ascending;
        let mut local: Vec<Act> = Vec::new();
        let mut header_sort: Option<SortKey> = None;

        let full = ui.max_rect();
        let top = ui.cursor().top();
        let header_bg = egui::Rect::from_min_size(
            egui::pos2(full.left(), top),
            egui::vec2(full.width(), 30.0),
        );
        ui.painter().rect_filled(header_bg, 0.0, p.header);

        let (hrect, _) = ui.allocate_exact_size(egui::vec2(full.width(), 30.0), egui::Sense::hover());
        ui.painter().hline(
            hrect.x_range(),
            hrect.bottom() - 0.5,
            egui::Stroke::new(1.0_f32, p.divider),
        );
        let total_w = hrect.width();
        let name_w = (total_w - 12.0 - 146.0 - 104.0 - 88.0 - 14.0).max(150.0);
        let mut x = hrect.left() + 12.0;
        for (label, key, w) in [
            ("名称", SortKey::Name, name_w),
            ("修改日期", SortKey::Modified, 146.0),
            ("类型", SortKey::Kind, 104.0),
            ("大小", SortKey::Size, 88.0),
        ] {
            let r = egui::Rect::from_min_size(egui::pos2(x, hrect.top()), egui::vec2(w, hrect.height()));
            let resp = ui.interact(r, ui.id().with(("hdr", key as u8)), egui::Sense::click());
            let active = sort == key;
            let text = if active {
                format!("{} {}", label, if asc { "▲" } else { "▼" })
            } else {
                label.to_string()
            };
            let color = if active { p.accent } else { p.text_weak };
            let font = egui::FontId::proportional(12.0);
            if key == SortKey::Size {
                ui.painter().text(
                    egui::pos2(r.right() - 12.0, r.center().y),
                    egui::Align2::RIGHT_CENTER,
                    text,
                    font,
                    color,
                );
            } else {
                let pad = if key == SortKey::Name { 0.0 } else { 8.0 };
                ui.painter().text(
                    egui::pos2(r.left() + pad, r.center().y),
                    egui::Align2::LEFT_CENTER,
                    text,
                    font,
                    color,
                );
            }
            if resp.clicked() {
                header_sort = Some(key);
            }
            x += w;
        }

        egui::ScrollArea::vertical()
            .auto_shrink([false, false])
            .show_rows(ui, row_h, n, |ui, range| {
                for k in range {
                    let idx = tab.visible[k];
                    let e = &tab.entries[idx];
                    let selected = tab.selection.contains(&e.path);
                    let modified = fs::format_time(e.modified);
                    let size = if e.is_dir {
                        "—".to_string()
                    } else {
                        fs::format_size(e.size)
                    };
                    let (rect, resp) = ui.allocate_exact_size(
                        egui::vec2(ui.available_width(), row_h),
                        egui::Sense::click(),
                    );
                    if selected {
                        ui.painter().rect_filled(rect, 0.0, p.selected);
                    } else if resp.hovered() {
                        ui.painter().rect_filled(rect, 0.0, p.hover);
                    }
                    let cy = rect.center().y;
                    let left = rect.left();
                    if let Some(tex) = icons.icon(&ctx, e.is_dir, &e.ext) {
                        let ir = egui::Rect::from_center_size(
                            egui::pos2(left + 20.0, cy),
                            egui::vec2(16.0, 16.0),
                        );
                        ui.painter().image(
                            tex.id(),
                            ir,
                            egui::Rect::from_min_max(egui::pos2(0.0, 0.0), egui::pos2(1.0, 1.0)),
                            egui::Color32::WHITE,
                        );
                    }
                    let name = truncate_to_width(ui, &e.name, name_w - 26.0, 12.5);
                    ui.painter().text(
                        egui::pos2(left + 34.0, cy),
                        egui::Align2::LEFT_CENTER,
                        name,
                        egui::FontId::proportional(12.5),
                        p.text,
                    );
                    ui.painter().text(
                        egui::pos2(left + 12.0 + name_w + 8.0, cy),
                        egui::Align2::LEFT_CENTER,
                        modified,
                        egui::FontId::proportional(11.5),
                        p.text_weak,
                    );
                    ui.painter().text(
                        egui::pos2(left + 12.0 + name_w + 146.0 + 8.0, cy),
                        egui::Align2::LEFT_CENTER,
                        truncate_to_width(ui, e.kind.as_str(), 96.0, 11.5),
                        egui::FontId::proportional(11.5),
                        p.text_weak,
                    );
                    ui.painter().text(
                        egui::pos2(left + 12.0 + name_w + 146.0 + 104.0 + 88.0 - 12.0, cy),
                        egui::Align2::RIGHT_CENTER,
                        size,
                        egui::FontId::proportional(11.5),
                        p.text_weak,
                    );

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
                }
            });

        if let Some(k) = header_sort {
            acts.push(Act::SetSort(k));
        }
        acts.extend(local);
    }

    fn ui_icons(&mut self, ui: &mut egui::Ui, acts: &mut Vec<Act>) {
        let p = theme::palette(self.dark);
        let i = self.active;
        let ctx = ui.ctx().clone();
        let n = self.tabs[i].visible.len();
        let tab = &self.tabs[i];
        let icons = &mut self.icons;
        let thumbs = &mut self.thumbs;
        let cell_w = 116.0;
        let cell_h = 112.0;
        let cols = ((ui.available_width() / cell_w).floor() as usize).max(1);
        let rows = (n + cols - 1) / cols;
        let mut local: Vec<Act> = Vec::new();

        egui::ScrollArea::vertical()
            .auto_shrink([false, false])
            .show_rows(ui, cell_h, rows, |ui, range| {
                for r in range {
                    ui.horizontal(|ui| {
                        ui.spacing_mut().item_spacing.x = 0.0;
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
                                ui.painter().rect_filled(rect.shrink(3.0), 6.0, p.selected);
                            } else if resp.hovered() {
                                ui.painter().rect_filled(rect.shrink(3.0), 6.0, p.hover);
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
                                    egui::vec2(72.0, 72.0)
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
                                    rect.center_top() + egui::vec2(0.0, 40.0),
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

                            let name = truncate_name(&e.name, 14);
                            ui.painter().text(
                                rect.center_bottom() - egui::vec2(0.0, 8.0),
                                egui::Align2::CENTER_BOTTOM,
                                name,
                                egui::FontId::proportional(12.0),
                                p.text,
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
        let p = theme::palette(self.dark);
        let i = self.active;
        let ctx = ui.ctx().clone();
        let n = self.tabs[i].visible.len();
        let tab = &self.tabs[i];
        let icons = &mut self.icons;
        let row_h = 28.0;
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
                        ui.painter().rect_filled(rect, 0.0, p.selected);
                    } else if resp.hovered() {
                        ui.painter().rect_filled(rect, 0.0, p.hover);
                    }

                    if let Some(tex) = icons.icon(&ctx, e.is_dir, &e.ext) {
                        let icon_rect = egui::Rect::from_center_size(
                            egui::pos2(rect.left() + 16.0, rect.center().y),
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
                        egui::pos2(rect.left() + 32.0, rect.center().y),
                        egui::Align2::LEFT_CENTER,
                        &e.name,
                        egui::FontId::proportional(12.5),
                        p.text,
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

fn truncate_name(name: &str, max_chars: usize) -> String {
    if name.chars().count() <= max_chars {
        name.to_string()
    } else {
        let s: String = name.chars().take(max_chars.saturating_sub(1)).collect();
        format!("{}…", s)
    }
}

fn truncate_to_width(ui: &egui::Ui, text: &str, max_w: f32, size: f32) -> String {
    let font = egui::FontId::proportional(size);
    let measure = |s: &str| {
        ui.fonts(|f| {
            f.layout_no_wrap(s.to_string(), font.clone(), egui::Color32::WHITE)
                .size()
                .x
        })
    };
    if measure(text) <= max_w {
        return text.to_string();
    }
    let mut out = String::new();
    for ch in text.chars() {
        let mut cand = out.clone();
        cand.push(ch);
        cand.push('…');
        if measure(&cand) > max_w {
            break;
        }
        out.push(ch);
    }
    out.push('…');
    out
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
