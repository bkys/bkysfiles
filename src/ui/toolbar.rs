use crate::app::{Act, BkysApp};
use crate::model::{SortKey, ViewMode};
use crate::ui::theme::{self, Icon, Palette};
use std::path::{Path, PathBuf};

impl BkysApp {
    pub fn ui_favorites_bar(&mut self, ui: &mut egui::Ui, acts: &mut Vec<Act>) {
        let p = theme::palette(self.dark);
        let current = self.tabs[self.active].path.clone();
        let favs = self.favorites.clone();
        ui.horizontal(|ui| {
            ui.spacing_mut().item_spacing = egui::vec2(4.0, 0.0);
            let (r, _) = ui.allocate_exact_size(egui::vec2(18.0, 24.0), egui::Sense::hover());
            theme::paint_icon(
                ui.painter(),
                egui::Rect::from_center_size(r.center(), egui::Vec2::splat(14.0)),
                p.accent,
                Icon::Star,
            );
            if favs.is_empty() {
                ui.add_space(2.0);
                ui.label(
                    egui::RichText::new("暂无收藏，点击右侧「收藏当前目录」")
                        .size(11.5)
                        .color(p.text_weak),
                );
            }
            for f in &favs {
                let name = f
                    .file_name()
                    .map(|s| s.to_string_lossy().to_string())
                    .unwrap_or_else(|| f.display().to_string());
                let resp = chip(ui, p, &truncate(&name, 16), &f.display().to_string());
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
            ui.with_layout(egui::Layout::right_to_left(egui::Align::Center), |ui| {
                if ui
                    .add(
                        egui::Button::new(
                            egui::RichText::new("☆ 收藏当前目录").size(11.5).color(p.text_mid),
                        )
                        .frame(false),
                    )
                    .on_hover_text("将当前文件夹添加到收藏")
                    .clicked()
                {
                    acts.push(Act::AddFavorite(current.clone()));
                }
            });
        });
        let rect = ui.max_rect();
        ui.painter().hline(
            rect.x_range(),
            rect.bottom() - 0.5,
            egui::Stroke::new(1.0_f32, p.divider),
        );
    }

    pub fn ui_action_bar(&mut self, ui: &mut egui::Ui, acts: &mut Vec<Act>) {
        let p = theme::palette(self.dark);
        let (has_sel, one) = {
            let t = &self.tabs[self.active];
            (!t.selection.is_empty(), t.selection.len() == 1)
        };
        let has_clip = self.clipboard.is_some();
        let size = egui::vec2(34.0, 30.0);
        ui.horizontal(|ui| {
            ui.spacing_mut().item_spacing.x = 2.0;
            if theme::icon_button(ui, p, size, Icon::NewFolder, true, false, "新建文件夹 (Ctrl+Shift+N)")
                .clicked()
            {
                acts.push(Act::NewFolder);
            }
            vdivider(ui, p);
            if theme::icon_button(ui, p, size, Icon::Copy, has_sel, false, "复制 (Ctrl+C)").clicked() {
                acts.push(Act::Copy);
            }
            if theme::icon_button(ui, p, size, Icon::Cut, has_sel, false, "剪切 (Ctrl+X)").clicked() {
                acts.push(Act::Cut);
            }
            if theme::icon_button(ui, p, size, Icon::Paste, has_clip, false, "粘贴 (Ctrl+V)").clicked()
            {
                acts.push(Act::Paste);
            }
            if theme::icon_button(ui, p, size, Icon::Delete, has_sel, false, "删除到回收站 (Delete)")
                .clicked()
            {
                acts.push(Act::Delete { permanent: false });
            }
            if theme::icon_button(ui, p, size, Icon::Rename, one, false, "重命名 (F2)").clicked() {
                acts.push(Act::Rename);
            }
            vdivider(ui, p);
            if theme::icon_button(ui, p, size, Icon::Refresh, true, false, "刷新 (F5)").clicked() {
                acts.push(Act::Refresh);
            }
            ui.with_layout(egui::Layout::right_to_left(egui::Align::Center), |ui| {
                if theme::icon_button(
                    ui,
                    p,
                    size,
                    Icon::Preview,
                    true,
                    self.show_preview,
                    "预览面板 (Ctrl+P)",
                )
                .clicked()
                {
                    acts.push(Act::TogglePreview);
                }
            });
        });
        let rect = ui.max_rect();
        ui.painter().hline(
            rect.x_range(),
            rect.bottom() - 0.5,
            egui::Stroke::new(1.0_f32, p.divider),
        );
    }

    pub fn ui_nav_bar(&mut self, ui: &mut egui::Ui, acts: &mut Vec<Act>) {
        let p = theme::palette(self.dark);
        let i = self.active;
        let (can_back, can_fwd, can_up) = {
            let t = &self.tabs[i];
            (
                t.hist_pos > 0,
                t.hist_pos + 1 < t.history.len(),
                t.path.parent().is_some(),
            )
        };
        let full = ui.available_rect_before_wrap();
        let (row, _) = ui.allocate_exact_size(egui::vec2(full.width(), 30.0), egui::Sense::hover());
        let mut row_ui = ui.new_child(
            egui::UiBuilder::new()
                .max_rect(row)
                .layout(egui::Layout::left_to_right(egui::Align::Center)),
        );
        row_ui.spacing_mut().item_spacing.x = 0.0;
        let cy = row.center().y;
        let btn = egui::vec2(28.0, 28.0);
        let mut x = row.left();
        let nav = |ui: &mut egui::Ui, x: f32, icon, enabled, tip: &str| {
            let r = egui::Rect::from_min_size(egui::pos2(x, cy - 14.0), btn);
            theme::icon_button_at(ui, p, r, icon, enabled, false, tip)
        };
        if nav(&mut row_ui, x, Icon::Back, can_back, "后退 (Alt+←)").clicked() {
            acts.push(Act::Back);
        }
        x += 30.0;
        if nav(&mut row_ui, x, Icon::Forward, can_fwd, "前进 (Alt+→)").clicked() {
            acts.push(Act::Forward);
        }
        x += 30.0;
        if nav(&mut row_ui, x, Icon::Up, can_up, "上一级 (Backspace)").clicked() {
            acts.push(Act::Up);
        }
        x += 36.0;

        let view_w = 3.0 * 28.0 + 2.0 * 2.0 + 34.0;
        let search_w = 220.0;
        let addr_w = (row.right() - x - search_w - view_w - 20.0).max(160.0);
        let addr_rect = egui::Rect::from_min_size(egui::pos2(x, cy - 15.0), egui::vec2(addr_w, 30.0));
        self.address_box(&mut row_ui, p, addr_rect, acts);
        x = addr_rect.right() + 6.0;

        let search_rect =
            egui::Rect::from_min_size(egui::pos2(x, cy - 15.0), egui::vec2(search_w, 30.0));
        self.search_box(&mut row_ui, p, search_rect, acts);
        x = search_rect.right() + 6.0;

        for (view, icon, tip) in [
            (ViewMode::Details, Icon::Details, "详细信息"),
            (ViewMode::Icons, Icon::Icons, "大图标"),
            (ViewMode::List, Icon::List, "列表"),
        ] {
            let r = egui::Rect::from_min_size(egui::pos2(x, cy - 14.0), btn);
            if theme::icon_button_at(&mut row_ui, p, r, icon, true, self.view == view, tip).clicked()
            {
                acts.push(Act::SetView(view));
            }
            x += 30.0;
        }
        x += 4.0;
        let more_rect = egui::Rect::from_min_size(egui::pos2(x, cy - 14.0), egui::vec2(34.0, 28.0));
        row_ui.scope_builder(
            egui::UiBuilder::new()
                .max_rect(more_rect)
                .layout(egui::Layout::left_to_right(egui::Align::Center)),
            |ui| {
                ui.menu_button(
                    egui::RichText::new("···").size(16.0).color(p.text_mid),
                    |ui| {
                        ui.set_min_width(150.0);
                        if ui.button("新建文件夹").clicked() {
                            acts.push(Act::NewFolder);
                            ui.close_menu();
                        }
                        if ui.button("重命名").clicked() {
                            acts.push(Act::Rename);
                            ui.close_menu();
                        }
                        if ui.button("新建标签页").clicked() {
                            acts.push(Act::NewTab);
                            ui.close_menu();
                        }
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
                        ui.separator();
                        if ui.button("复制路径").clicked() {
                            acts.push(Act::CopyPath);
                            ui.close_menu();
                        }
                        if ui.button("属性").clicked() {
                            acts.push(Act::Properties);
                            ui.close_menu();
                        }
                        if ui.button("收藏当前目录").clicked() {
                            acts.push(Act::AddFavorite(self.tabs[self.active].path.clone()));
                            ui.close_menu();
                        }
                        ui.separator();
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
                        if ui.button("关于 bkysfiles").clicked() {
                            acts.push(Act::About);
                            ui.close_menu();
                        }
                    },
                );
            },
        );
    }

    fn address_box(
        &mut self,
        ui: &mut egui::Ui,
        p: Palette,
        rect: egui::Rect,
        acts: &mut Vec<Act>,
    ) {
        ui.painter().rect(
            rect,
            egui::Rounding::same(4.0),
            p.panel,
            egui::Stroke::new(1.0_f32, p.divider),
        );
        let refresh_rect = egui::Rect::from_min_max(
            egui::pos2(rect.right() - 30.0, rect.top() + 3.0),
            egui::pos2(rect.right() - 4.0, rect.bottom() - 3.0),
        );
        let inner = egui::Rect::from_min_max(
            egui::pos2(rect.left() + 6.0, rect.top() + 3.0),
            egui::pos2(refresh_rect.left() - 2.0, rect.bottom() - 3.0),
        );

        if self.path_editing {
            let resp = ui.put(
                inner,
                egui::TextEdit::singleline(&mut self.path_edit)
                    .frame(false)
                    .desired_width(inner.width())
                    .font(egui::FontId::proportional(12.5)),
            );
            if self.path_focus {
                resp.request_focus();
                self.path_focus = false;
            }
            if resp.has_focus() && ui.input(|i| i.key_pressed(egui::Key::Enter)) {
                let path = self.path_edit.trim().to_string();
                if !path.is_empty() {
                    acts.push(Act::Navigate(PathBuf::from(path)));
                }
                self.path_editing = false;
            }
            if ui.input(|i| i.key_pressed(egui::Key::Escape)) {
                self.path_editing = false;
            }
        } else {
            let path = self.tabs[self.active].path.clone();
            let mut crumbs = crumbs_of(&path);
            let sep_w = 13.0;
            let mut widths: Vec<f32> = crumbs
                .iter()
                .map(|(label, _)| text_width(ui, label, 12.5) + 12.0)
                .collect();
            let mut total: f32 = widths.iter().sum::<f32>()
                + sep_w * (crumbs.len().saturating_sub(1)) as f32;
            let mut hidden = false;
            while total > inner.width() - 4.0 && crumbs.len() > 1 {
                crumbs.remove(0);
                widths.remove(0);
                total = widths.iter().sum::<f32>()
                    + sep_w * (crumbs.len().saturating_sub(1)) as f32;
                hidden = true;
            }
            let mut bx = inner.left();
            let mut clicked: Option<PathBuf> = None;
            let mut start_edit = false;
            if hidden {
                let w = text_width(ui, "…", 12.5) + 12.0;
                let r = egui::Rect::from_min_size(
                    egui::pos2(bx, inner.center().y - 12.0),
                    egui::vec2(w, 24.0),
                );
                let resp = ui.interact(r, ui.id().with("crumb_more"), egui::Sense::click());
                if resp.clicked() {
                    start_edit = true;
                }
                ui.painter().text(
                    r.center(),
                    egui::Align2::CENTER_CENTER,
                    "…",
                    egui::FontId::proportional(12.5),
                    p.text_weak,
                );
                bx = r.right();
                theme::paint_icon(
                    ui.painter(),
                    egui::Rect::from_center_size(
                        egui::pos2(bx + sep_w / 2.0, inner.center().y),
                        egui::Vec2::splat(8.0),
                    ),
                    p.text_weak,
                    Icon::ChevronRight,
                );
                bx += sep_w;
            }
            for (k, (label, target)) in crumbs.iter().enumerate() {
                let w = widths[k];
                let r = egui::Rect::from_min_size(
                    egui::pos2(bx, inner.center().y - 12.0),
                    egui::vec2(w, 24.0),
                );
                let resp = ui.interact(
                    r,
                    ui.id().with(("crumb", k, label.as_str())),
                    egui::Sense::click(),
                );
                if resp.hovered() {
                    ui.painter().rect_filled(r, 3.0, p.hover);
                }
                ui.painter().text(
                    r.center(),
                    egui::Align2::CENTER_CENTER,
                    label,
                    egui::FontId::proportional(12.5),
                    p.text,
                );
                if resp.clicked() {
                    clicked = Some(target.clone());
                }
                bx = r.right();
                if k + 1 < crumbs.len() {
                    theme::paint_icon(
                        ui.painter(),
                        egui::Rect::from_center_size(
                            egui::pos2(bx + sep_w / 2.0, inner.center().y),
                            egui::Vec2::splat(8.0),
                        ),
                        p.text_weak,
                        Icon::ChevronRight,
                    );
                    bx += sep_w;
                }
            }
            if bx < inner.right() {
                let blank = egui::Rect::from_min_max(
                    egui::pos2(bx, inner.top()),
                    egui::pos2(inner.right(), inner.bottom()),
                );
                let resp = ui.interact(blank, ui.id().with("addr_blank"), egui::Sense::click());
                if resp.double_clicked() {
                    start_edit = true;
                }
            }
            if let Some(path) = clicked {
                acts.push(Act::Navigate(path));
            }
            if start_edit {
                acts.push(Act::EditPath);
            }
        }

        let resp = ui.interact(
            refresh_rect,
            ui.id().with("addr_refresh"),
            egui::Sense::click(),
        );
        if resp.hovered() {
            ui.painter().rect_filled(refresh_rect, 3.0, p.hover);
        }
        theme::paint_icon(
            ui.painter(),
            egui::Rect::from_center_size(refresh_rect.center(), egui::Vec2::splat(14.0)),
            p.text_mid,
            Icon::Refresh,
        );
        if resp.clicked() {
            acts.push(Act::Refresh);
        }
    }

    fn search_box(
        &mut self,
        ui: &mut egui::Ui,
        p: Palette,
        rect: egui::Rect,
        acts: &mut Vec<Act>,
    ) {
        let searching = self.search.is_some();
        let border = if searching { p.accent } else { p.divider };
        ui.painter().rect(
            rect,
            egui::Rounding::same(4.0),
            p.panel,
            egui::Stroke::new(1.0_f32, border),
        );
        theme::paint_icon(
            ui.painter(),
            egui::Rect::from_center_size(
                egui::pos2(rect.left() + 15.0, rect.center().y),
                egui::Vec2::splat(14.0),
            ),
            if searching { p.accent } else { p.text_weak },
            Icon::Search,
        );
        let right_pad = if searching { 28.0 } else { 6.0 };
        let inner = egui::Rect::from_min_max(
            egui::pos2(rect.left() + 28.0, rect.top() + 3.0),
            egui::pos2(rect.right() - right_pad, rect.bottom() - 3.0),
        );
        let resp = ui.put(
            inner,
            egui::TextEdit::singleline(&mut self.search_input)
                .frame(false)
                .desired_width(inner.width())
                .hint_text("快速搜索")
                .font(egui::FontId::proportional(12.5)),
        );
        if self.filter_focus {
            resp.request_focus();
            self.filter_focus = false;
        }
        if resp.changed() {
            let i = self.active;
            self.tabs[i].filter = self.search_input.clone();
            self.tabs[i].rebuild_visible();
        }
        let mut clear = false;
        if resp.has_focus() && ui.input(|i| i.key_pressed(egui::Key::Enter)) {
            acts.push(Act::StartSearch);
        }
        if resp.has_focus() && ui.input(|i| i.key_pressed(egui::Key::Escape)) {
            clear = true;
        }
        if searching {
            let xr = egui::Rect::from_center_size(
                egui::pos2(rect.right() - 15.0, rect.center().y),
                egui::Vec2::splat(18.0),
            );
            let r = ui.interact(xr, ui.id().with("search_exit"), egui::Sense::click());
            if r.hovered() {
                ui.painter().circle_filled(xr.center(), 9.0, p.hover);
            }
            theme::paint_icon(ui.painter(), xr.shrink(4.0), p.text_mid, Icon::Close);
            if r.clicked() {
                acts.push(Act::ExitSearch);
            }
        }
        if clear {
            self.search_input.clear();
            let i = self.active;
            self.tabs[i].filter.clear();
            self.tabs[i].rebuild_visible();
            if searching {
                acts.push(Act::ExitSearch);
            }
        }
    }
}

fn chip(ui: &mut egui::Ui, p: Palette, label: &str, tip: &str) -> egui::Response {
    let font = egui::FontId::proportional(12.0);
    let tw = text_width(ui, label, 12.0);
    let (rect, resp) = ui.allocate_exact_size(egui::vec2(tw + 36.0, 24.0), egui::Sense::click());
    if resp.hovered() {
        ui.painter().rect_filled(rect, 4.0, p.hover);
    }
    theme::paint_icon(
        ui.painter(),
        egui::Rect::from_center_size(
            egui::pos2(rect.left() + 12.0, rect.center().y),
            egui::Vec2::splat(14.0),
        ),
        p.text_mid,
        Icon::Folder,
    );
    ui.painter().text(
        egui::pos2(rect.left() + 23.0, rect.center().y),
        egui::Align2::LEFT_CENTER,
        label,
        font,
        p.text,
    );
    resp.on_hover_text(tip)
}

fn vdivider(ui: &mut egui::Ui, p: Palette) {
    ui.add_space(4.0);
    let (rect, _) = ui.allocate_exact_size(egui::vec2(1.0, 18.0), egui::Sense::hover());
    ui.painter().vline(
        rect.center().x,
        rect.y_range(),
        egui::Stroke::new(1.0_f32, p.divider),
    );
    ui.add_space(4.0);
}

fn text_width(ui: &egui::Ui, text: &str, size: f32) -> f32 {
    let font = egui::FontId::proportional(size);
    ui.fonts(|f| {
        f.layout_no_wrap(text.to_string(), font, egui::Color32::WHITE)
            .size()
            .x
    })
}

fn truncate(text: &str, max: usize) -> String {
    let count = text.chars().count();
    if count <= max {
        text.to_string()
    } else {
        let mut s: String = text.chars().take(max.saturating_sub(1)).collect();
        s.push('…');
        s
    }
}

fn crumbs_of(path: &Path) -> Vec<(String, PathBuf)> {
    let mut out = Vec::new();
    let mut acc = PathBuf::new();
    let mut prefix: Option<String> = None;
    for comp in path.components() {
        match comp {
            std::path::Component::Prefix(p) => {
                acc.push(p.as_os_str());
                prefix = Some(p.as_os_str().to_string_lossy().to_string());
            }
            std::path::Component::RootDir => {
                acc.push(std::path::MAIN_SEPARATOR.to_string());
                if let Some(label) = prefix.take() {
                    out.push((label, acc.clone()));
                } else {
                    out.push(("\\".to_string(), acc.clone()));
                }
            }
            std::path::Component::Normal(s) => {
                acc.push(s);
                out.push((s.to_string_lossy().to_string(), acc.clone()));
            }
            _ => {}
        }
    }
    if out.is_empty() {
        out.push((path.display().to_string(), path.to_path_buf()));
    }
    out
}
