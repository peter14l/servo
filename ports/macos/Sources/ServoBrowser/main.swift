import AppKit

let app = NSApplication.shared
app.setActivationPolicy(.regular)

let wc = BrowserWindowController()
wc.showWindow(nil)

app.activate()
