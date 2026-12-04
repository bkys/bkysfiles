#![cfg_attr(not(debug_assertions), windows_subsystem = "windows")]

mod app;
mod config;
mod fs;
mod model;
mod shell;
mod ui;

use app::BkysApp;

fn main() -> eframe::Result<()> {
    let options = eframe::NativeOptions {
        viewport: egui::ViewportBuilder::default()
            .with_inner_size([1180.0, 720.0])
            .with_min_inner_size([760.0, 460.0])
            .with_title("bkysfiles"),
        ..Default::default()
    };
    eframe::run_native(
        "bkysfiles",
        options,
        Box::new(|cc| Ok(Box::new(BkysApp::new(cc)))),
    )
}
