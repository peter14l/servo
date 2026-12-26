#!/usr/bin/env python3

# This Source Code Form is subject to the terms of the Mozilla Public
# License, v. 2.0. If a copy of the MPL was not distributed with this
# file, You can obtain one at https://mozilla.org/MPL/2.0/.

"""Fail if C API sources contain panic/unwrap-style constructs.

The C ABI boundary must not panic across extern "C". Servo's C API wrappers
should convert failures to ServoError/null/false. This is a lightweight static
guard; it complements tests/fuzzing.

Unit tests (`#[cfg(test)]` modules) legitimately use assert!/unwrap to check
behaviour, so they are excluded from the scan; the guard targets the shipped
non-test API surface.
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
CFG_TEST = re.compile(r"#\[cfg\(test\)\]")
MOD = re.compile(r"\bmod\s+\w+")


def _in_test_module(lines: list[str]) -> list[bool]:
    """Return a per-line boolean: True if the line is inside a #[cfg(test)] module."""
    skip = [False] * len(lines)
    i = 0
    n = len(lines)
    while i < n:
        if CFG_TEST.search(lines[i]):
            # Find the next `mod` declaration; if present, skip its body.
            j = i + 1
            while j < n and not lines[j].strip():
                j += 1
            if j < n and MOD.search(lines[j]):
                # Brace-match from the `mod` line to the end of the module.
                depth = 0
                started = False
                k = j
                while k < n:
                    depth += lines[k].count("{") - lines[k].count("}")
                    if "{" in lines[k]:
                        started = True
                    if started and depth == 0:
                        break
                    k += 1
                # Mark everything from the cfg(test) line through the module close.
                for m in range(i, min(k + 1, n)):
                    skip[m] = True
                i = k + 1
                continue
        i += 1
    return skip


def main() -> int:
    bad: list[str] = []
    for path in sorted(CAPI.rglob("*.rs")):
        lines = path.read_text(encoding="utf-8", errors="ignore").splitlines()
        skip = _in_test_module(lines)
        for i, line in enumerate(lines, 1):
            if skip[i - 1]:
                continue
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
    print(f"OK: no panic/unwrap/expect/assert/todo macros found under {CAPI.relative_to(ROOT)} (tests excluded)")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
