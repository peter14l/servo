/* This Source Code Form is subject to the terms of the Mozilla Public
 * License, v. 2.0. If a copy of the MPL was not distributed with this
 * file, You can obtain one at https://mozilla.org/MPL/2.0/. */

#![no_main]

use libfuzzer_sys::fuzz_target;
use servo_url::ServoUrl;

fuzz_target!(|data: &[u8]| {
    // Exercise the URL parser with arbitrary bytes treated as UTF-8 input.
    // The parser must never panic or allocate unboundedly on hostile input.
    if let Ok(input) = std::str::from_utf8(data) {
        let _ = ServoUrl::parse(input);
        // Also exercise relative resolution against a fixed base.
        if let Ok(base) = ServoUrl::parse("https://example.com/a/b/c") {
            let _ = base.join(input);
        }
    }
});
