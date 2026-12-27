/* This Source Code Form is subject to the terms of the Mozilla Public
 * License, v. 2.0. If a copy of the MPL was not distributed with this
 * file, You can obtain one at https://mozilla.org/MPL/2.0/. */

#![no_main]

use libfuzzer_sys::fuzz_target;
use net::http_loader::{parse_coep_require_corp, parse_corp_header};

fuzz_target!(|data: &[u8]| {
    let Ok(val) = http::HeaderValue::from_bytes(data) else {
        return;
    };
    let mut headers = http::HeaderMap::new();
    headers.insert("cross-origin-resource-policy", val.clone());
    headers.insert("cross-origin-embedder-policy", val);
    let _ = parse_corp_header(&headers);
    let _ = parse_coep_require_corp(&headers);
});
