#![no_main]

use libfuzzer_sys::fuzz_target;
use net::cookie::{CookieSource, ServoCookie};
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
