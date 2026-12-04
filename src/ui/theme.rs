use egui::{
    Color32, FontFamily, FontId, Painter, Rect, Response, Rounding, Sense, Stroke, Ui, Vec2,
};

#[derive(Clone, Copy)]
pub struct Palette {
    pub accent: Color32,
    pub accent_tint: Color32,
    pub bg: Color32,
    pub panel: Color32,
    pub header: Color32,
    pub text: Color32,
    pub text_mid: Color32,
    pub text_weak: Color32,
    pub divider: Color32,
    pub hover: Color32,
    pub hover_strong: Color32,
    pub selected: Color32,
    pub disabled: Color32,
    pub scrollbar: Color32,
    pub scrollbar_hover: Color32,
}

pub fn palette(dark: bool) -> Palette {
    if dark {
        Palette {
            accent: Color32::from_rgb(58, 160, 255),
            accent_tint: Color32::from_rgb(21, 52, 82),
            bg: Color32::from_rgb(23, 24, 26),
            panel: Color32::from_rgb(31, 32, 35),
            header: Color32::from_rgb(36, 38, 42),
            text: Color32::from_rgb(232, 234, 237),
            text_mid: Color32::from_rgb(185, 190, 198),
            text_weak: Color32::from_rgb(138, 145, 159),
            divider: Color32::from_rgb(50, 53, 58),
            hover: Color32::from_rgb(42, 44, 48),
            hover_strong: Color32::from_rgb(52, 55, 60),
            selected: Color32::from_rgb(18, 57, 92),
            disabled: Color32::from_rgb(90, 96, 104),
            scrollbar: Color32::from_rgb(74, 80, 88),
            scrollbar_hover: Color32::from_rgb(112, 120, 130),
        }
    } else {
        Palette {
            accent: Color32::from_rgb(0, 145, 255),
            accent_tint: Color32::from_rgb(229, 243, 255),
            bg: Color32::from_rgb(238, 241, 245),
            panel: Color32::WHITE,
            header: Color32::from_rgb(247, 248, 250),
            text: Color32::from_rgb(31, 35, 41),
            text_mid: Color32::from_rgb(78, 89, 105),
            text_weak: Color32::from_rgb(138, 145, 159),
            divider: Color32::from_rgb(229, 232, 236),
            hover: Color32::from_rgb(242, 244, 247),
            hover_strong: Color32::from_rgb(233, 237, 242),
            selected: Color32::from_rgb(229, 243, 255),
            disabled: Color32::from_rgb(191, 198, 208),
            scrollbar: Color32::from_rgb(201, 206, 214),
            scrollbar_hover: Color32::from_rgb(160, 168, 180),
        }
    }
}

pub fn apply(ctx: &egui::Context, dark: bool) {
    let p = palette(dark);
    let mut style = (*ctx.style()).clone();
    style.spacing.item_spacing = Vec2::new(8.0, 4.0);
    style.spacing.button_padding = Vec2::new(10.0, 4.0);
    style.spacing.scroll.bar_width = 8.0;
    style.spacing.scroll.floating = false;

    let mut visuals = if dark {
        egui::Visuals::dark()
    } else {
        egui::Visuals::light()
    };
    visuals.override_text_color = Some(p.text);
    visuals.panel_fill = p.panel;
    visuals.window_fill = p.panel;
    visuals.extreme_bg_color = p.panel;
    visuals.faint_bg_color = p.header;
    visuals.window_rounding = Rounding::same(8.0);
    visuals.menu_rounding = Rounding::same(6.0);
    visuals.window_shadow = egui::epaint::Shadow {
        offset: Vec2::new(0.0, 4.0),
        blur: 18.0,
        spread: 0.0,
        color: Color32::from_black_alpha(40),
    };
    visuals.popup_shadow = visuals.window_shadow;
    visuals.hyperlink_color = p.accent;
    visuals.selection.bg_fill = p.selected;
    visuals.selection.stroke = Stroke::new(1.0_f32, p.accent);

    visuals.widgets.noninteractive.bg_fill = p.panel;
    visuals.widgets.noninteractive.weak_bg_fill = p.panel;
    visuals.widgets.noninteractive.bg_stroke = Stroke::new(1.0_f32, p.divider);
    visuals.widgets.noninteractive.fg_stroke = Stroke::new(1.0_f32, p.text_mid);

    visuals.widgets.inactive.bg_fill = Color32::TRANSPARENT;
    visuals.widgets.inactive.weak_bg_fill = Color32::TRANSPARENT;
    visuals.widgets.inactive.bg_stroke = Stroke::NONE;
    visuals.widgets.inactive.fg_stroke = Stroke::new(1.0_f32, p.scrollbar);

    visuals.widgets.hovered.bg_fill = p.hover;
    visuals.widgets.hovered.weak_bg_fill = p.hover;
    visuals.widgets.hovered.bg_stroke = Stroke::NONE;
    visuals.widgets.hovered.fg_stroke = Stroke::new(1.0_f32, p.scrollbar_hover);

    visuals.widgets.active.bg_fill = p.hover_strong;
    visuals.widgets.active.weak_bg_fill = p.hover_strong;
    visuals.widgets.active.bg_stroke = Stroke::NONE;
    visuals.widgets.active.fg_stroke = Stroke::new(1.0_f32, p.scrollbar_hover);

    visuals.widgets.open.bg_fill = p.hover;
    visuals.widgets.open.weak_bg_fill = p.hover;
    visuals.widgets.open.bg_stroke = Stroke::new(1.0_f32, p.divider);

    style.visuals = visuals;
    style.text_styles = [
        (
            egui::TextStyle::Body,
            FontId::new(12.5, FontFamily::Proportional),
        ),
        (
            egui::TextStyle::Button,
            FontId::new(12.5, FontFamily::Proportional),
        ),
        (
            egui::TextStyle::Small,
            FontId::new(11.5, FontFamily::Proportional),
        ),
        (
            egui::TextStyle::Heading,
            FontId::new(15.0, FontFamily::Proportional),
        ),
        (
            egui::TextStyle::Monospace,
            FontId::new(12.0, FontFamily::Monospace),
        ),
    ]
    .into();
    ctx.set_style(style);
}

#[derive(Clone, Copy, PartialEq, Eq)]
pub enum Icon {
    Back,
    Forward,
    Up,
    Refresh,
    Search,
    NewFolder,
    Copy,
    Cut,
    Paste,
    Delete,
    Rename,
    Details,
    Icons,
    List,
    More,
    Preview,
    Star,
    Drive,
    Folder,
    Close,
    Plus,
    ChevronRight,
}

pub fn paint_icon(painter: &Painter, rect: Rect, color: Color32, icon: Icon) {
    let s = rect.width() / 16.0;
    let x = |v: f32| rect.left() + v * s;
    let y = |v: f32| rect.top() + v * s;
    let p = |a: f32, b: f32| egui::pos2(x(a), y(b));
    let stroke = Stroke::new((1.5 * s).max(1.0), color);
    let thin = Stroke::new((1.3 * s).max(0.9), color);
    let line = |pts: Vec<egui::Pos2>| {
        painter.add(egui::Shape::line(pts, stroke));
    };
    let line_thin = |pts: Vec<egui::Pos2>| {
        painter.add(egui::Shape::line(pts, thin));
    };

    match icon {
        Icon::Back => line(vec![p(10.4, 3.0), p(5.4, 8.0), p(10.4, 13.0)]),
        Icon::Forward => line(vec![p(5.6, 3.0), p(10.6, 8.0), p(5.6, 13.0)]),
        Icon::Up => {
            line(vec![p(8.0, 13.0), p(8.0, 4.4)]);
            line(vec![p(4.0, 8.2), p(8.0, 4.2), p(12.0, 8.2)]);
        }
        Icon::Refresh => {
            let mut pts = Vec::new();
            for i in 0..=28 {
                let a = -0.5 + (i as f32 / 28.0) * 5.7;
                pts.push(p(8.0 + 5.0 * a.cos(), 8.0 + 5.0 * a.sin()));
            }
            line(pts);
            let (cx, cy) = (8.0 + 5.0 * (-0.5f32).cos(), 8.0 + 5.0 * (-0.5f32).sin());
            line(vec![
                p(cx - 2.2, cy - 0.2),
                p(cx, cy),
                p(cx + 0.3, cy - 2.4),
            ]);
        }
        Icon::Search => {
            painter.circle_stroke(p(7.0, 7.0), 3.7 * s, stroke);
            line(vec![p(9.8, 9.8), p(13.6, 13.6)]);
        }
        Icon::NewFolder => {
            let mut pts = vec![
                p(1.6, 4.2),
                p(6.2, 4.2),
                p(7.4, 5.8),
                p(14.4, 5.8),
                p(14.4, 13.0),
                p(1.6, 13.0),
            ];
            pts.push(p(1.6, 4.2));
            line(pts);
            line(vec![p(11.0, 7.6), p(11.0, 11.2)]);
            line(vec![p(9.2, 9.4), p(12.8, 9.4)]);
        }
        Icon::Copy => {
            painter.rect_stroke(
                Rect::from_min_max(p(2.0, 5.6), p(9.4, 14.0)),
                Rounding::same(1.0),
                thin,
            );
            painter.rect_stroke(
                Rect::from_min_max(p(6.6, 2.0), p(14.0, 10.4)),
                Rounding::same(1.0),
                thin,
            );
        }
        Icon::Cut => {
            painter.circle_stroke(p(3.4, 12.2), 1.5 * s, thin);
            painter.circle_stroke(p(7.0, 12.2), 1.5 * s, thin);
            line(vec![p(4.5, 11.1), p(13.0, 3.2)]);
            line(vec![p(6.0, 11.1), p(11.8, 5.4)]);
        }
        Icon::Paste => {
            painter.rect_stroke(
                Rect::from_min_max(p(3.8, 3.6), p(12.6, 14.0)),
                Rounding::same(1.0),
                thin,
            );
            painter.rect_stroke(
                Rect::from_min_max(p(5.8, 1.8), p(10.6, 4.4)),
                Rounding::same(1.0),
                thin,
            );
            line_thin(vec![p(6.4, 7.6), p(10.2, 7.6)]);
            line_thin(vec![p(6.4, 10.2), p(10.2, 10.2)]);
        }
        Icon::Delete => {
            line(vec![p(2.8, 4.2), p(13.2, 4.2)]);
            line(vec![p(6.2, 4.2), p(6.2, 2.6), p(9.8, 2.6), p(9.8, 4.2)]);
            painter.rect_stroke(
                Rect::from_min_max(p(4.2, 4.2), p(11.8, 13.6)),
                Rounding::same(1.2),
                thin,
            );
            line_thin(vec![p(6.6, 6.6), p(6.6, 11.2)]);
            line_thin(vec![p(9.4, 6.6), p(9.4, 11.2)]);
        }
        Icon::Rename => {
            line(vec![p(3.4, 12.6), p(11.8, 4.2)]);
            line_thin(vec![p(9.8, 2.6), p(13.4, 6.2)]);
            painter.add(egui::Shape::convex_polygon(
                vec![p(2.4, 13.8), p(4.6, 13.4), p(2.8, 11.6)],
                color,
                Stroke::NONE,
            ));
        }
        Icon::Details => {
            for yy in [4.0, 7.0, 10.0, 13.0] {
                line_thin(vec![p(2.0, yy), p(14.0, yy)]);
            }
        }
        Icon::Icons => {
            for (a, b) in [(2.0, 2.0), (9.4, 2.0), (2.0, 9.4), (9.4, 9.4)] {
                painter.rect_stroke(
                    Rect::from_min_max(p(a, b), p(a + 4.6, b + 4.6)),
                    Rounding::same(0.8),
                    thin,
                );
            }
        }
        Icon::List => {
            for yy in [4.0, 8.0, 12.0] {
                painter.circle_filled(p(3.2, yy), 1.0 * s, color);
                line_thin(vec![p(5.8, yy), p(14.0, yy)]);
            }
        }
        Icon::More => {
            for xx in [4.0, 8.0, 12.0] {
                painter.circle_filled(p(xx, 8.0), 1.2 * s, color);
            }
        }
        Icon::Preview => {
            painter.rect_stroke(
                Rect::from_min_max(p(2.0, 3.2), p(14.0, 12.8)),
                Rounding::same(1.2),
                thin,
            );
            line_thin(vec![p(9.2, 3.2), p(9.2, 12.8)]);
        }
        Icon::Star => {
            let cx = 8.0;
            let cy = 8.2;
            let mut pts = Vec::new();
            for i in 0..10 {
                let r = if i % 2 == 0 { 5.4 } else { 2.3 };
                let a = -std::f32::consts::FRAC_PI_2 + i as f32 * std::f32::consts::PI / 5.0;
                pts.push(p(cx + r * a.cos(), cy + r * a.sin()));
            }
            painter.add(egui::Shape::convex_polygon(pts, color, Stroke::NONE));
        }
        Icon::Drive => {
            painter.rect_stroke(
                Rect::from_min_max(p(2.0, 4.8), p(14.0, 11.2)),
                Rounding::same(1.4),
                thin,
            );
            line_thin(vec![p(4.2, 8.0), p(6.6, 8.0)]);
            painter.circle_filled(p(11.2, 8.0), 0.9 * s, color);
        }
        Icon::Folder => {
            let mut pts = vec![
                p(1.6, 4.2),
                p(6.2, 4.2),
                p(7.4, 5.8),
                p(14.4, 5.8),
                p(14.4, 13.0),
                p(1.6, 13.0),
            ];
            pts.push(p(1.6, 4.2));
            line_thin(pts);
        }
        Icon::Close => {
            line_thin(vec![p(4.6, 4.6), p(11.4, 11.4)]);
            line_thin(vec![p(11.4, 4.6), p(4.6, 11.4)]);
        }
        Icon::Plus => {
            line(vec![p(8.0, 3.6), p(8.0, 12.4)]);
            line(vec![p(3.6, 8.0), p(12.4, 8.0)]);
        }
        Icon::ChevronRight => line_thin(vec![p(6.4, 4.6), p(10.0, 8.0), p(6.4, 11.4)]),
    }
}

pub fn primary_button(ui: &mut Ui, p: Palette, text: &str) -> Response {
    ui.add(
        egui::Button::new(
            egui::RichText::new(text)
                .size(12.5)
                .color(Color32::WHITE),
        )
        .fill(p.accent)
        .rounding(Rounding::same(4.0))
        .min_size(Vec2::new(78.0, 26.0)),
    )
}

pub fn secondary_button(ui: &mut Ui, p: Palette, text: &str) -> Response {
    ui.add(
        egui::Button::new(
            egui::RichText::new(text)
                .size(12.5)
                .color(p.text_mid),
        )
        .fill(p.panel)
        .stroke(Stroke::new(1.0_f32, p.divider))
        .rounding(Rounding::same(4.0))
        .min_size(Vec2::new(78.0, 26.0)),
    )
}

pub fn icon_button_at(
    ui: &mut Ui,
    p: Palette,
    rect: Rect,
    icon: Icon,
    enabled: bool,
    selected: bool,
    tip: &str,
) -> Response {
    let sense = if enabled { Sense::click() } else { Sense::hover() };
    let id = egui::Id::new((
        "icon_btn_at",
        icon as u8,
        rect.left().to_bits(),
        rect.top().to_bits(),
    ));
    let resp = ui.interact(rect, id, sense);
    if selected {
        ui.painter().rect_filled(rect, 5.0, p.accent_tint);
    } else if enabled && resp.hovered() {
        ui.painter().rect_filled(rect, 5.0, p.hover);
    }
    let color = if !enabled {
        p.disabled
    } else if selected {
        p.accent
    } else {
        p.text_mid
    };
    let icon_size = (rect.height() - 12.0).clamp(14.0, 18.0);
    paint_icon(
        ui.painter(),
        Rect::from_center_size(rect.center(), Vec2::splat(icon_size)),
        color,
        icon,
    );
    if tip.is_empty() {
        resp
    } else {
        resp.on_hover_text(tip)
    }
}

pub fn icon_button(
    ui: &mut Ui,
    p: Palette,
    size: Vec2,
    icon: Icon,
    enabled: bool,
    selected: bool,
    tip: &str,
) -> Response {
    let sense = if enabled { Sense::click() } else { Sense::hover() };
    let (rect, resp) = ui.allocate_exact_size(size, sense);
    if selected {
        ui.painter().rect_filled(rect, 5.0, p.accent_tint);
    } else if enabled && resp.hovered() {
        ui.painter().rect_filled(rect, 5.0, p.hover);
    }
    let color = if !enabled {
        p.disabled
    } else if selected {
        p.accent
    } else {
        p.text_mid
    };
    let icon_size = (size.y - 12.0).clamp(14.0, 18.0);
    let ir = Rect::from_center_size(rect.center(), Vec2::splat(icon_size));
    paint_icon(ui.painter(), ir, color, icon);
    if tip.is_empty() {
        resp
    } else {
        resp.on_hover_text(tip)
    }
}
