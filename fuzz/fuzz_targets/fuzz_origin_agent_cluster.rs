/* This Source Code Form is subject to the terms of the Mozilla Public
 * License, v. 2.0. If a copy of the MPL was not distributed with this
 * file, You can obtain one at https://mozilla.org/MPL/2.0/. */

#![no_main]

use libfuzzer_sys::fuzz_target;
use net::http_loader::parse_origin_agent_cluster_header;

fuzz_target!(|data: &[u8]| {
    let Ok(val) = http::HeaderValue::from_bytes(data) else {
        return;
    };
    let mut headers = http::HeaderMap::new();
    headers.insert("origin-agent-cluster", val);
    let _ = parse_origin_agent_cluster_header(&headers);
});
