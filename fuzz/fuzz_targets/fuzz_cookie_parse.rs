/* This Source Code Form is subject to the terms of the Mozilla Public
 * License, v. 2.0. If a copy of the MPL was not distributed with this
 * file, You can obtain one at https://mozilla.org/MPL/2.0/. */

#![no_main]

use libfuzzer_sys::fuzz_target;
use net::cookie::ServoCookie;
use net_traits::CookieSource;
use servo_url::ServoUrl;

fuzz_target!(|data: &[u8]| {
    let Ok(input) = std::str::from_utf8(data) else {
        return;
    };
    let Some((cookie_str, partition)) = input.split_once('\n') else {
        return;
    };
    let Ok(url) = ServoUrl::parse("https://example.com/path") else {
        return;
    };
    let _ = ServoCookie::from_cookie_string_with_partition(
        cookie_str,
        &url,
        CookieSource::HTTP,
        (!partition.is_empty()).then(|| partition.to_string()),
    );
});
