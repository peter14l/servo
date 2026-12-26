#!/usr/bin/env python3

# This Source Code Form is subject to the terms of the Mozilla Public
# License, v. 2.0. If a copy of the MPL was not distributed with this
# file, You can obtain one at https://mozilla.org/MPL/2.0/.

"""Fail if C API sources contain panic/unwrap-style constructs.

The C ABI boundary must not panic across extern "C". Servo's C API wrappers
should convert failures to ServoError/null/false. This is a lightweight static
guard; it complements tests/fuzzing.
"""

from __future__ import annotations

import pathlib
import re

ROOT = pathlib.Path(__file__).resolve().parents[2]
CAPI = ROOT / "ffi" / "capi"
PAT = re.compile(
    r"\b(unwrap\(|expect\(|panic!\(|assert!\(|assert_eq!\(|"
    r"assert_ne!\(|unimplemented!\(|todo!\()"
)
# Allowlist lines that are comments/docs only is not needed; we scan code lines.


def main() -> int:
    bad: list[str] = []
    for path in sorted(CAPI.rglob("*.rs")):
        for i, line in enumerate(
            path.read_text(encoding="utf-8", errors="ignore").splitlines(), 1
        ):
            stripped = line.strip()
            if stripped.startswith("//"):
                continue
            if PAT.search(line):
                bad.append(f"{path.relative_to(ROOT)}:{i}:{stripped}")
    if bad:
        print("C API panic/unwrap guard failed:")
        for item in bad:
            print(item)
        return 1
    print(
        f"OK: no panic/unwrap/expect/assert/todo macros found under {CAPI.relative_to(ROOT)}"
    )
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
