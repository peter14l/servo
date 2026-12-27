# Cross-Platform Native Browser Implementation Plan (GitHub Actions Only)

## Goal Description

Build and harden thin, memory-efficient, native-UI browser shells around this Servo engine across **Windows, macOS, Linux, and Android**—without introducing a second web/JS runtime (no Electron/WebView2)—and verify every platform exclusively via **GitHub Actions** (zero local builds or tests).

- **Windows (`ports/windows/`)**: Upgrade the existing Win32 C++17 shell to C++20 and close the remaining native integration gaps (IME composition forwarding, UI Automation accessibility, and DirectComposition readiness).
- **macOS (`ports/macos/`)**: Create a thin Swift + AppKit + `CAMetalLayer` shell linking `servo_capi`.
- **Linux (`ports/linux/`)**: Create a thin Rust + GTK4 / `libadwaita` Wayland-first shell.
- **Android (`support/android/`)**: Productize the Kotlin + `SurfaceView` + JNI shell into a reusable AAR + APK pipeline.

---

## Selected Architecture Decisions (Approved)

- **Windows Shell**: **Pure C++20 + Win32 + DirectComposition + IME + UI Automation** (lowest RAM, ~10–20 MB, no WinUI 3 XAML runtime overhead).
- **Linux Engine Link**: Standalone Rust crate (`ports/linux/`) with **GTK4 / `libadwaita`** linking **`servo-capi` (`cdylib`)**, keeping all 4 shells on a uniform C ABI and keeping `ci.yml` free of GTK system dependencies.
- **macOS Packaging**: **Unsigned `.app` / `.zip`** artifact (`servo-macos-browser.zip`) built on `macos-15` (no Apple Developer signing secrets required).

---

## Proposed Architecture

```mermaid
flowchart TB
    subgraph Engine["Servo Engine Core"]
        ServoRust["components/servo (Rust)"]
        ServoCAPI["ffi/capi (servo_capi)"]
        ServoRust --> ServoCAPI
    end

    subgraph Shells["Thin Native Platform Shells"]
        Win["Windows: C++20 + Win32 + DComp + IME + UIA"]
        Mac["macOS: Swift + AppKit + Metal"]
        Lin["Linux: Rust + GTK4 / libadwaita"]
        And["Android: Kotlin + SurfaceView + JNI"]
    end

    ServoCAPI --> Win
    ServoCAPI --> Mac
    ServoCAPI --> Lin
    ServoCAPI --> And
```

---

## Proposed Changes

### 1. Windows Native Browser (`ports/windows/`)

- **MODIFY `ports/windows/CMakeLists.txt`**:
  - Upgrade `CMAKE_CXX_STANDARD` from `17` to `20`.
  - Link `imm32`, `uiautomationcore`, and `dcomp` alongside existing Win32 libraries (`dwmapi`, `uxtheme`, `comctl32`, etc.).
- **MODIFY `ports/windows/src/servo_view_host.cpp` & `ports/windows/src/servo_view_host.h`**:
  - Add Win32 IME message handlers (`WM_IME_STARTCOMPOSITION`, `WM_IME_COMPOSITION`, `WM_IME_ENDCOMPOSITION`, `WM_IME_CHAR`) using `ImmGetContext` / `ImmGetCompositionStringW` and forward committed/composition text to `servo_webview_*` IME/key APIs (adding `servo_webview_notify_ime_*` to `ffi/capi/webview.rs` if not already exposed).
  - Add `WM_GETOBJECT` handler exposing a minimal `IRawElementProviderSimple` root for the web viewport and browser chrome so Windows Narrator / UI Automation can inspect window/document state.
  - Add optional DirectComposition (`IDCompositionDevice` / `IDCompositionVisual`) surface hosting path alongside `servo_rendering_context_create_windows_hwnd`.
- **MODIFY `ports/windows/tests/test_browser_unit.cpp`**:
  - Add unit tests for C++20 build compatibility, IME composition state transitions, and UIA provider basics (executed by `ctest` in `.github/workflows/windows-browser.yml`).

---

### 2. macOS Native Browser (`ports/macos/` + CI)

- **NEW `ports/macos/` (Swift Package / AppKit Shell)**:
  - `Package.swift`: SwiftPM executable target `ServoBrowser` linking `libservo_capi.dylib` and system frameworks (`AppKit`, `Metal`, `QuartzCore`).
  - `Sources/ServoBrowser/AppDelegate.swift`: `NSApplication` lifecycle, menu bar, and `servo_init` / `servo_spin_event_loop` integration on `CFRunLoop`.
  - `Sources/ServoBrowser/BrowserWindowController.swift`: Native `NSWindow` with unified titlebar, tab strip, omnibox (`NSTextField`), and navigation actions.
  - `Sources/ServoBrowser/ServoView.swift`: `NSView` backed by `CAMetalLayer` / `NSOpenGLView` creating a `RenderingContext` via `servo_rendering_context_create_window` and forwarding mouse/keyboard/scroll/VoiceOver (`NSAccessibility`) events.
- **NEW `.github/workflows/macos-browser.yml`**:
  - Runs on `macos-15` when `ports/macos/**`, `ffi/capi/**`, or `components/**` change.
  - Builds `servo-capi` (`cargo cinstall -p servo-capi --release`), builds `ports/macos` (`swift build -c release`), runs `swift test`, bundles `ServoBrowser.app` with `libservo_capi.dylib` (`@executable_path/../Frameworks`), and uploads `servo-macos-browser.zip`.

---

### 3. Linux Native Browser (`ports/linux/` + CI)

- **NEW `ports/linux/` (Rust + GTK4 / `libadwaita`)**:
  - `Cargo.toml`: Standalone crate (`[workspace]`) depending on `gtk4`, `libadwaita`, and linking `servo-capi` (`cdylib`).
  - `src/main.rs` & `src/window.rs`: `adw::ApplicationWindow` with `adw::HeaderBar`, `adw::TabBar`/`adw::TabView`, omnibox (`gtk4::Entry`), and dark/light theme sync.
  - `src/webview_widget.rs`: `gtk4::GLArea` / Wayland subsurface host driving `WebView` paint/present, pointer/keyboard/IME (`gtk4::IMMulticontext`), and AT-SPI accessibility.
- **NEW `.github/workflows/linux-browser.yml`**:
  - Runs on `ubuntu-24.04` when `ports/linux/**`, `ffi/capi/**`, or `components/**` change.
  - Installs `libgtk-4-dev`, `libadwaita-1-dev`, and Servo system deps (`./.github/actions/setup-servo-deps`), builds `servo-capi` (`cargo cinstall -p servo-capi --release`), builds `ports/linux` (`cargo build --release`), runs `cargo test`, and uploads `servo-linux-browser.tar.gz`.

---

### 4. Android Native Browser (`support/android/` + CI)

- **MODIFY `support/android/apk/servoview/build.gradle.kts` & `support/android/apk/app/`**:
  - Ensure `servoview` packages cleanly as a reusable **Android AAR** (`SurfaceView` + `ANativeWindow` / `HardwareBuffer` + JNI bridge to `servo-capi` / `libsimpleservo2`).
  - Expose clean Kotlin lifecycle hooks (`onPause`, `onResume`, `onTrimMemory`, `IME` `InputConnection`, and `AccessibilityNodeProvider`).
- **MODIFY `.github/workflows/android.yml`**:
  - Build and upload both the `servoview` AAR and the `ServoBrowser` APK artifacts on pushes/PRs touching `support/android/**` or `ffi/capi/**`.

---

## Verification Plan

### Automated Tests (GitHub Actions Only)
1. **Windows**: `.github/workflows/windows-browser.yml` (`cmake --build`, `ctest --test-dir build-browser -C Release --output-on-failure`, `servo-windows-browser-setup.zip` artifact).
2. **macOS**: `.github/workflows/macos-browser.yml` (`cargo cinstall`, `swift build`, `swift test`, `servo-macos-browser.zip` artifact).
3. **Linux**: `.github/workflows/linux-browser.yml` (`cargo test -p servo-linux-browser`, `cargo build --release`, `servo-linux-browser.tar.gz` artifact).
4. **Android**: `.github/workflows/android.yml` (Gradle AAR + APK build & upload).
5. **Core Engine & Security**: `.github/workflows/ci.yml`, `.github/workflows/embedding-api.yml`, `.github/workflows/security-audit.yml`, and `.github/workflows/main.yml` (`Lint`).

### Manual Verification
- Download the uploaded GitHub Actions artifacts (`servo-windows-browser-setup.zip`, `servo-macos-browser.zip`, `servo-linux-browser.tar.gz`, Android APK) and smoke-test launch, tab creation, URL navigation, IME input, and window resize on each target OS.
