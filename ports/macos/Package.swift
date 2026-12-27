// swift-tools-version:5.9
import PackageDescription

let package = Package(
    name: "ServoBrowser",
    platforms: [.macOS(.v14)],
    products: [.executable(name: "ServoBrowser", targets: ["ServoBrowser"])],
    targets: [
        .executableTarget(
            name: "ServoBrowser",
            path: "Sources/ServoBrowser",
            linkerSettings: [
                .linkedLibrary("servo_capi"),
                .linkedFramework("AppKit"),
                .linkedFramework("Metal"),
                .linkedFramework("QuartzCore"),
                .linkedFramework("Metal"),
            ]
        )
    ]
)
