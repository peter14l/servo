# WPT Meta-Expectation Recount Baseline Report

> [!IMPORTANT]
> This document is a **static recount of non-default expectations** in `tests/wpt/meta`.
> It is **not** a live WPT pass-rate measurement. No WPT test execution run has produced
> this report; it reflects metadata recorded in the repository tree.
>
> Live execution evidence lives elsewhere and must not be conflated with these numbers:
> `WPT_STRICT_BASELINE.md` (last published live run `45396797175`, 2026-11-24) and, for the
> declared-vs-executed scope question, `WPT_COVERAGE_SCOPE.md`.

**Generated:** 2026-12-07T20:04:50.949299+00:00 | **Source:** `meta_expectations` (static tree recount)
**Tree:** `8d6b1cf0e6394adda030447ee3237ab700d4112e` (`origin/main` when regenerated 2026-12-08)

## Live execution status (2026-12-10)

> This is the live-execution counterpart to the static recount below. The two must not be
> conflated: the `146,705 FAIL` count below is recorded metadata, not a live failure count
> and not a pass rate.

| Item | Value |
|---|---|
| Latest `main` full WPT run (Linux 20 + Windows 5) | `48605177760` attempt 2, `main` at `1385acbd8e733609edfee3efebd2c546b67b5a47`; **`WPT Evidence Gate` success** |
| Linux chunks | **20/20 success**; `wpt-full-logs-linux`, `wpt-live-report-linux`, `wpt-scope-report-linux` present |
| Linux assertion pass rate (executed subset) | **88.21%** (3,405/3,860), 22 report objects |
| Linux harness `OK` rate (not conformance) | 10.86% (226/2,081); 111 `OK` files still contain failing assertions |
| Linux declared vs executed | 20 chunks: 60,054 declared / 0 excluded by `include.ini` / 2,079 started / 2,079 ended / 31,574 left in a runner queue / 80 queue-drop events / 26,401 neither (`wpt-scope-report-linux`) |
| Windows chunks | 5/5 **executed**, but **chunks 1 and 2 failed their tests**; 3, 4, 5 passed. `wpt-full-logs-windows` and `wpt-live-report-windows` present |
| Windows assertion pass rate (executed subset) | **88.59%** (3,386/3,822), 7 report objects; harness `OK` 226/2,081 (10.86%); 109 `OK` files with failing assertions |
| Pre-merge Linux evidence (history) | PR run `48040802934` (head `1d2ac3832b1`, 4 chunks): 88.37% (3,313/3,749); scope 31,702 queued / 16 drop events |

The Windows row is the honest one: the platform now **executes** and publishes a rate, and
two of its five chunks fail. That is measured conformance, not a green Windows platform.

Artifacts are per-run and immutable: download `wpt-live-report-linux`,
`wpt-live-report-windows`, and `wpt-scope-report-linux` from the run IDs above. The
inclusion/queue-drop caveat is measured in `docs/embedding/WPT_COVERAGE_SCOPE.md`.

## Expectations Baseline (Static tree analysis)

- **Total Expectation Files:** 18,774
- **Total Non-Default Entries:** 154,588

### Outcome Breakdown in `tests/wpt/meta`

| Status | Entry Count | Share of Failures |
|---|---:|---:|
| `FAIL` | 146,705 | 94.90% |
| `ERROR` | 2,609 | 1.69% |
| `NOTRUN` | 2,473 | 1.60% |
| `TIMEOUT` | 2,388 | 1.54% |
| `` | 226 | 0.15% |
| `PRECONDITION_FAILED` | 122 | 0.08% |
| `CRASH` | 32 | 0.02% |
| `[FAIL, PASS]` | 20 | 0.01% |
| `[PASS, FAIL]` | 5 | 0.00% |
| `[PASS, TIMEOUT]` | 2 | 0.00% |
| `[FAIL, TIMEOUT, PASS]` | 1 | 0.00% |
| `[TIMEOUT, OK]` | 1 | 0.00% |
| `[FAIL, TIMEOUT]` | 1 | 0.00% |
| `[TIMEOUT, FAIL]` | 1 | 0.00% |
| `[FAIL, PASS, TIMEOUT]` | 1 | 0.00% |
| `PASS` | 1 | 0.00% |

### Top Test Suites with Non-Pass Entries

| Test Suite | Top Outcomes |
|---|---|
| `css` | FAIL: 52,356, TIMEOUT: 248, NOTRUN: 209, ERROR: 141, [FAIL, PASS]: 11 |
| `html` | FAIL: 27,223, TIMEOUT: 1,027, NOTRUN: 570, : 223, ERROR: 158 |
| `editing` | FAIL: 23,781, ERROR: 6, TIMEOUT: 5, NOTRUN: 5 |
| `svg` | FAIL: 8,537, ERROR: 247, TIMEOUT: 86, NOTRUN: 35 |
| `input-events` | FAIL: 2,974, TIMEOUT: 6, NOTRUN: 4 |
| `webnn` | FAIL: 2,906, ERROR: 3, NOTRUN: 3 |
| `service-workers` | FAIL: 2,083, NOTRUN: 161, TIMEOUT: 72, ERROR: 21, CRASH: 1 |
| `WebCryptoAPI` | FAIL: 2,036, ERROR: 2 |
| `fetch` | FAIL: 1,419, NOTRUN: 272, ERROR: 148, TIMEOUT: 82, [FAIL, PASS]: 9 |
| `mimesniff` | FAIL: 1,928 |
| `url` | FAIL: 1,820, CRASH: 2, ERROR: 1 |
| `domparsing` | FAIL: 1,609 |
| `IndexedDB` | FAIL: 1,270, ERROR: 187, TIMEOUT: 17 |
| `webgl` | FAIL: 1,325 |
| `dom` | FAIL: 1,234, ERROR: 27, TIMEOUT: 25, NOTRUN: 7, PRECONDITION_FAILED: 6 |
| `wasm` | NOTRUN: 423, ERROR: 395, FAIL: 377, TIMEOUT: 102 |
| `content-security-policy` | FAIL: 767, TIMEOUT: 104, NOTRUN: 62, ERROR: 19, CRASH: 1 |
| `resource-timing` | FAIL: 813, NOTRUN: 90, TIMEOUT: 31, ERROR: 12, CRASH: 1 |
| `pointerevents` | FAIL: 751, PRECONDITION_FAILED: 78, TIMEOUT: 39, NOTRUN: 27, ERROR: 18 |
| `webaudio` | FAIL: 832, NOTRUN: 32, ERROR: 17, TIMEOUT: 15 |

## Cookie Partitioning (CHIPS) Status Note

Partitioned (`Partitioned`) cookie parsing and storage keying are implemented (`components/net/cookie.rs`), and `SameSiteContext.partition_key` is populated with the top-level site on send in `components/net/http_loader.rs:same_site_context_for_request` (W2.6). Partitioned cookies are now transmitted on matching-partition requests and withheld otherwise.

## Execution & Regeneration

This static baseline and the live execution reports are both calculated with
`etc/ci/wpt_pass_rate.py`, but from different inputs. Keep them separate.

```bash
# Static recount of meta expectations (this document). Canonical JSON: wpt_baseline.json
python etc/ci/wpt_pass_rate.py \
  --meta-dir tests/wpt/meta \
  --output-markdown docs/embedding/WPT_CONFORMANCE_BASELINE.md \
  --output-json docs/embedding/wpt_baseline.json

# Live pass rate from executed wptreport JSON (per run, pinned to a revision)
python etc/ci/wpt_pass_rate.py \
  --reports-dir <path-to-wptreport> \
  --expected-revision <sha> \
  --run-id <run-id> \
  --output-markdown <live-report>.md \
  --output-json <live-report>.json
```

`--output-markdown` rewrites this file from scratch. It does **not** regenerate the
`Cookie Partitioning (CHIPS) Status Note` or this section — preserve both by hand when
regenerating, or generate to a temporary path and merge the tables.

Static expectations record what the tree *tolerates*; they are not results. A `FAIL` entry
here means "expected to fail", not "failed in a run". Never present the counts above as a
pass rate.
