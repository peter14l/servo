/* This Source Code Form is subject to the terms of the Mozilla Public
 * License, v. 2.0. If a copy of the MPL was not distributed with this
 * file, You can obtain one at https://mozilla.org/MPL/2.0/. */

#![no_main]

use libfuzzer_sys::fuzz_target;

fuzz_target!(|data: &[u8]| {
    // Exercise HTTP header value parsing with arbitrary bytes. Header values
    // must reject invalid inputs (control chars, invalid obs-text, etc.) without
    // panicking, and accept valid ones without UB.
    let _ = http::HeaderValue::from_bytes(data);

    // Exercise header name parsing as well (token syntax).
    let _ = http::header::HeaderName::from_bytes(data);
});
