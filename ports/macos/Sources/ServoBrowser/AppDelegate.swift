import AppKit

@main
final class AppDelegate: NSObject, NSApplicationDelegate {
    var windowController: BrowserWindowController?

    func applicationDidFinishLaunching(_ notification: Notification) {
        let wc = BrowserWindowController()
        wc.showWindow(nil)
        self.windowController = wc
    }

    func applicationShouldTerminateAfterLastWindowClosed(_ sender: NSApplication) -> Bool { true }
}
