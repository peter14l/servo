use gtk4::prelude::*;
use libadwaita as adw;
use libadwaita::prelude::*;

fn main() {
    let app = adw::Application::builder()
        .application_id("org.servo.browser")
        .build();
    app.connect_activate(|app| {
        let window = adw::ApplicationWindow::builder()
            .application(app)
            .title("Servo Browser")
            .default_width(1024)
            .default_height(768)
            .build();
        let header = adw::HeaderBar::new();
        let tab_view = adw::TabView::new();
        let tab_bar = adw::TabBar::new();
        tab_bar.set_view(Some(&tab_view));
        let omnibox = gtk4::Entry::new();
        omnibox.set_placeholder_text(Some("Enter URL"));
        let box_ = gtk4::Box::new(gtk4::Orientation::Vertical, 0);
        box_.append(&tab_bar);
        box_.append(&omnibox);
        box_.append(&tab_view);
        window.set_titlebar(Some(&header));
        window.set_content(Some(&box_));
        window.present();
    });
    app.run();
}
