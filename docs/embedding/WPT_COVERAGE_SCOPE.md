# WPT Coverage Scope (2026-12-08)

> **Update 2026-12-10 — confirmed on a full `main` run.** The same pipeline was measured on
> the 20-chunk `main` run `48605177760` attempt 2 (`1385acbd8e73`, artifact
> `wpt-scope-report-linux`): 60,054 declared, 0 excluded by `include.ini`, 2,079 started and
> finished, **31,574 left in a runner queue across 80 drop events**, 26,401 neither started
> nor dropped. The shape and the conclusion below are unchanged; the tables in this document
> remain the 4-chunk `pull_request` measurement because they are pinned to their own run.

This document measures what the default Servo WPT run actually executes. It is a
report, not a change: `tests/wpt/include.ini`, `tests/wpt/meta/**`, and the CI
matrix are untouched.

## Source of the numbers

| Item | Value |
|---|---|
| Workflow run | [`48040802934`](https://github.com/peter14l/servo/actions/runs/48040802934) |
| Event | `pull_request` (PR #14) |
| Head commit | `1d2ac3832b1aa924cadf1ff573e680a99cb7763b` |
| Merge commit (`github.sha`) | `c352e6d24eeb87a797bcbeb333bed24ecbbc4178` |
| Platform | Linux only (the PR preset does not run Windows WPT) |
| Chunks | 4 (`linux-pr` preset) |
| Artifact | `wpt-full-logs-linux` (merged `linux/raw/*.log` and `linux/wptreport/*.json`) |

The numbers below were produced locally with the tool added in this plan, then
confirmed against the CI artifact published for this run:

```powershell
python etc/ci/wpt_scope_report.py `
  --logs-dir <downloaded>/linux/raw `
  --include-ini tests/wpt/include.ini `
  --meta-dir tests/wpt/meta `
  --output-markdown wpt-scope-linux.md `
  --output-json wpt-scope-linux.json
```

The `wpt-scope-report-linux` CI artifact was uploaded by the `Process WPT
Results` job of run `48040802934`; the values in this document are identical to
the locally computed report from the same inputs.

## Measured funnel

| Stage | Count | Share of declared |
|---|---:|---:|
| Declared in `suite_start` (sum of 4 chunks) | 60,054 | 100% |
| Included by `tests/wpt/include.ini` | 60,054 | 100% |
| Excluded by `tests/wpt/include.ini` | 0 | 0% |
| Started (`test_start`) | 2,079 | 3.5% |
| Produced a terminal result (`test_end`) | 2,079 | 3.5% |
| Logged as left in a runner queue | 31,702 | 52.8% |
| Declared but neither started nor logged as queued/dropped | 26,273 | 43.7% |

Terminal statuses of the 2,079 executed tests:

| Status | Count |
|---|---:|
| `SKIP` | 1,854 |
| `OK` | 224 |
| `TIMEOUT` | 1 |

Per chunk:

| Chunk | Declared | Included | Excluded | Included+started | Started | Ended | Left in queue | Terminal statuses |
|---|---:|---:|---:|---:|---:|---:|---:|---|
| 1 | 14,912 | 14,912 | 0 | 515 | 515 | 515 | 7,785 | SKIP: 461, OK: 54 |
| 2 | 14,924 | 14,924 | 0 | 492 | 492 | 492 | 7,872 | SKIP: 434, OK: 58 |
| 3 | 15,205 | 15,205 | 0 | 567 | 567 | 567 | 8,055 | SKIP: 509, OK: 58 |
| 4 | 15,013 | 15,013 | 0 | 505 | 505 | 505 | 7,990 | SKIP: 450, OK: 54, TIMEOUT: 1 |

## What `include.ini` actually does

`tests/wpt/include.ini` is an indentation-based tree with inheritance:

- the root is `skip: true`;
- 90 top-level sections, of which 87 set `skip: false`;
- nested sections override their nearest ancestor (`[webvtt]` is skipped, but
  `[webvtt/api]` and `[webvtt/parsing]` are included; `[web-animations]` is
  skipped except `[web-animations/interfaces]`).

Because almost every top-level suite is enabled, applying `include.ini` to the
declared list in this run excluded **zero** tests. The executed subset is
therefore **not** explained by `include.ini`.

This contradicts the earlier working assumption (recorded in
`AUDIT_2026-12-08.md` §"The last WPT run") that `include.ini` filters the run to
a curated subset of ~104 tests per chunk. The ~104-520 executed tests per chunk
are real, but the filter is not `include.ini`.

## What the logs say about the gap

The raw log records two distinct losses:

1. **Runner queue drops.** Each chunk logs 4 aggregate `Tests left in the queue: ...
   and N others` records at `CRITICAL` (16 in total), plus one `Test left in the
   queue: ...` `DEBUG` line per discarded test. The table counts the **distinct
   test URLs** from the per-test lines, so a test is counted once. Summed per
   chunk, 7,785-8,055 distinct tests were still queued when a runner manager
   stopped. The run summary then reports only the tests that did start
   (`Ran 492 tests ... 491 ran as expected`). A green "0 unexpected" result is
   therefore a statement about ~500 tests per chunk, not about the ~15,000
   declared. No dropped URL also appears in `test_start`, so the two sets are
   disjoint.
2. **Declared but never dispatched.** A further 26,273 declared tests produced
   neither `test_start` nor a queue-drop record. The log does not state why
   (candidate causes include test-type filtering or manifest grouping), so this
   report does **not** attribute them. They need a follow-up investigation with
   the same artifact.

The per-chunk executed total (~500) is roughly constant: the 20-chunk full run
executed ~104 per chunk and the 4-chunk smoke executes ~520 per chunk, both
totalling ~2,080. Changing the chunk count does not change the executed total.

## Honest conclusion

- The default run executes about **2,080 of 60,054 declared tests** (~3.5%).
- `include.ini` includes every test declared in this run; it is not the filter.
- The dominant observable loss is the runner queue drop (~31,700 tests). The
  remaining ~26,000 are unaccounted for by the log.
- "0 unexpected" and the published pass rate describe the executed subset only.
  They are not full-suite conformance numbers, and the assertion pass rate is a
  separate signal from the harness `OK` count (see `wpt_pass_rate.py`).
- The WPT evidence gate proves that per-SHA artifacts exist; it does not prove
  that the declared suite ran. Both facts must be stated together.

## Decision (P6.4, human gate)

Recommendation: **keep the current scope for PR smoke and main CI**, but do not
describe it as a curated subset. Before expanding `include.ini` (which would
multiply CI time), investigate and fix the runner queue drops, because they
discard work the harness has already declared. Expanding the manifest while
95% of it is dropped would not increase coverage.

If coverage is expanded later, do it as a separate, measured follow-up with a
per-suite cost estimate and a staged rollout. Do not combine it with this plan.
