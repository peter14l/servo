import AppKit
import QuartzCore
import Metal

final class ServoView: NSView {
    override var isFlipped: Bool { true }
    let metalLayer = CAMetalLayer()

    override init(frame frameRect: NSRect) {
        super.init(frame: frameRect)
        wantsLayer = true
        layer = metalLayer
        metalLayer.device = MTLCreateSystemDefaultDevice()
        metalLayer.pixelFormat = .bgra8Unorm
    }
    required init?(coder: NSCoder) { fatalError() }

    override func makeBackingLayer() -> CALayer { metalLayer }

    override func mouseDown(with event: NSEvent) { /* forward to servo */ }
    override func keyDown(with event: NSEvent) { /* forward to servo */ }
    override func scrollWheel(with event: NSEvent) { /* forward to servo */ }
}
