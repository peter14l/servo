# Servo Embedder Integration Quickstart

This guide covers embedding Servo via the C embedding API (`ffi/capi`).

## 1. Build Servo

### Prerequisites

- Rust toolchain (stable)
- A C compiler (clang or gcc)
- `pkg-config` and system dependencies for your platform
- A linker (lld or system linker)

### Build

```bash
# Build the C API library
cargo build -p servo-capi --release

# Build the shared library (platform-specific output)
# Linux: libservo_capi.so
# macOS: libservo_capi.dylib
# Windows: servo_capi.dll
```

## 2. Link Against Servo

Add the Servo shared library to your embedder's link step:

```c
// Linux/macOS
-lservo_capi

// Windows
servo_capi.lib
```

Include the public header:

```c
#include "servo_capi.h"
```

## 3. Initialize Servo

```c
#include <stdio.h>
#include "servo_capi.h"

int main(void) {
    // Optional: install a panic hook for crash telemetry
    servo_capi_install_panic_hook();

    // Create Servo options
    ServoOptions *opts = servo_options_new();
    servo_options_set_hidpi_scale_factor(opts, 1.0);

    // Create the Servo engine instance
    Servo *servo = servo_create(opts);
    if (!servo) {
        fprintf(stderr, "Failed to create Servo engine\n");
        return 1;
    }

    // ... create web views, load URLs, etc. ...

    // Shutdown
    servo_free(servo);
    servo_options_free(opts);
    return 0;
}
```

## 4. Create a WebView

```c
// Create a builder
ServoWebViewBuilder *builder = servo_webview_builder_create(servo);

// Configure the builder
servo_webview_builder_set_url(builder, "https://example.com");
servo_webview_builder_set_size(builder, 1280, 720);
servo_webview_builder_set_hidpi_scale_factor(builder, 1.0);

// Build the WebView (consumes the builder)
ServoWebView *webview = servo_webview_builder_build(builder);
if (!webview) {
    fprintf(stderr, "Failed to create WebView\n");
    return 1;
}

// The WebView is now alive. Use it:
// servo_webview_load(webview, "https://another-example.com");

// Free when done
servo_webview_free(webview);
servo_free(servo);
```

## 5. Message Passing (Native ↔ JS)

```c
// JS → Native: register a message handler
servo_webview_add_message_handler(webview, my_handler, user_data);

// Native → JS: post a message
ServoMessage msg = {
    .type = SERVO_MESSAGE_TYPE_JSON,
    .data = "{\"action\": \"navigate\", \"url\": \"https://example.com\"}",
};
servo_webview_post_message(webview, &msg);
```

## 6. Handle Lifecycle

All handles created by the C API must be explicitly freed:

| Handle | Free function |
|--------|--------------|
| `Servo` | `servo_free()` |
| `ServoWebViewBuilder` | `servo_webview_builder_free()` |
| `ServoWebView` | `servo_webview_free()` |
| `ServoValue` | `servo_value_free()` |
| `ServoDictionaryValue` | `servo_dictionary_free()` |
| `ServoListValue` | `servo_list_value_free()` |
| `ServoRequestContext` | `servo_request_context_free()` |
| `ServoNetworkManager` | `servo_network_manager_free()` |
| `ServoUserContentManager` | `servo_user_content_manager_free()` |
| `ServoSiteDataManager` | `servo_site_data_manager_free()` |

Double-freeing a handle returns `ServoError::InvalidArgument` — it is not a crash.

## 7. Error Handling

All C API functions return `ServoError`:

- `ServoError::Ok` — success
- `ServoError::NullArgument` — a required pointer was NULL
- `ServoError::InvalidArgument` — a handle was invalid or already freed
- `ServoError::InvalidUtf8` — a C string was not valid UTF-8
- `ServoError::InvalidState` — the object is in an invalid state for the operation

Never ignore the return value. Check it on every call.

## 8. Crash Telemetry

Call `servo_capi_install_panic_hook()` early in your initialization to capture
panic backtraces at the FFI boundary. The hook logs via the standard `log`
crate and chains to any previously installed hook.

## 9. Threading

The C API is not thread-safe by default. All calls on a given `Servo` or
`ServoWebView` instance must happen on the same thread unless explicitly
documented otherwise. Use message passing (`servo_webview_post_message`) to
communicate between threads.

## 10. Versioning

The C API is pre-1.0. Breaking changes bump the MINOR version. See
`ABI_STABILITY.md` for the stability policy and `RELEASE.md` for the release
process.
