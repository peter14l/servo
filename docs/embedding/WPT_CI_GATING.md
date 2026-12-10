# WPT CI Gating — Operator Guide (2026-12-08)

This is the practical guide for the WPT/CI gates added by
`docs/embedding/WPT_CI_GATING_PLAN.md`. It explains what runs, what evidence is
required, how to read the reports, and what to do when the gate is red.

> **Status:** the change is merged to `main` (`1385acbd8e73`, PR #14) and the `main-wpt-gate`
> ruleset (id 29008057) requires the `WPT Evidence Gate` status check on
> `refs/heads/main`. The gate has passed on PR runs and on the `main` push run
> `48605177760` attempt 2 (SHA `1385acbd8e73`), which produced both the Linux and Windows
> artifact pairs. Before that, on the same run's attempt 1, it correctly **failed** when the
> Windows build aborted in a pre-existing ccache step and no Windows artifact existed.

## 1. What runs where

| Trigger | Workflows | WPT scope | Evidence required by the gate |
|---|---|---|---|
| `pull_request` | `Main` → `Linux (Unit Tests, WPT)` + `Lint` | Linux, **4 chunks** | `wpt-full-logs-linux`, `wpt-live-report-linux` |
| `push` to `main` | `Main` → `full` matrix | Linux **20 chunks** + Windows **5 chunks** | the Linux pair **and** `wpt-full-logs-windows`, `wpt-live-report-windows` |
| `merge_group` | `Main` → `full` matrix | Linux 20 + Windows 5 | Linux + Windows |
| `workflow_dispatch` of `Main` | `Main` → `fail-fast full` | Linux 20 + Windows 5 | Linux + Windows |
| `workflow_dispatch` of `Linux` | `Linux` (build + WPT) | caller chooses `wpt`, `number-of-wpt-chunks`, `wpt-args` | **no gate** (direct dispatch) |
| `workflow_dispatch` of `Windows` | `Windows` (build + WPT) | 5 chunks (fixed) | **no gate** (direct dispatch) |
| `workflow_dispatch` of `WPT` (P9.1) | `Linux` + `Windows` WPT only | caller chooses chunks (Linux); Windows 5 | **no gate** (direct dispatch) |
| Scheduled WPT import | `scheduled-wpt-import.yml` | upstream sync | not a verification run |

Notes:

- The dedicated `WPT` workflow (ticket **P9.1**, `.github/workflows/wpt.yml`) exists and is
  the cheapest way to get branch evidence: it runs Linux and Windows WPT only, with no
  `Lint` and no `fail-fast` whole-matrix cancellation. It does **not** run the gate.
- `Windows WPT Tests` (`windows-wpt.yml`) downloads the
  `<profile>-binary-windows-zip` artifact produced by the build in the *same*
  run. Dispatching that reusable workflow by itself will fail at the download
  step; dispatch `Windows` with `wpt=true` instead.
- `WPT Export` (`pull_request_target`) is unrelated to WPT verification. Its
  `startup_failure` is a pre-existing repository-policy issue, not this gate.
- The scheduled sync run is allowed to use `--always-succeed`. It is **not**
  evidence and must never be counted as a verification pass.

## 2. Artifacts you must check

| Artifact | Files | Meaning |
|---|---|---|
| `wpt-full-logs-linux` | `linux/raw/*.log`, `linux/wptreport/*.json` | raw run + per-chunk `wptreport` |
| `wpt-live-report-linux` | `wpt-live-linux.md`, `wpt-live-linux.json` | live pass rate for this SHA |
| `wpt-scope-report-linux` | `wpt-scope-linux.md`, `wpt-scope-linux.json` | declared vs executed scope |
| `wpt-full-logs-windows` | `windows/...` | raw run + per-chunk `wptreport` |
| `wpt-live-report-windows` | `wpt-live-windows.md`, `wpt-live-windows.json` | live pass rate (Windows) |
| `stable-unexpected-results-*` | aggregated filtered log | unexpected-result audit |

The evidence gate (`etc/ci/check_wpt_evidence.py`) checks **artifact names on the
current run**, not job names:

- `pull_request` → Linux pair only (the PR preset never runs Windows).
- `push` / `merge_group` / `workflow_dispatch` → Linux pair **and** Windows pair.

Expired artifacts are ignored. Pagination is handled; the script is stdlib-only.

## 3. Run WPT on demand

Linux (any branch):

```powershell
gh workflow run linux.yml --ref <branch> `
  -f wpt=true -f number-of-wpt-chunks=4 -f profile=checked-release
```

Windows (any branch; always 5 chunks):

```powershell
gh workflow run windows.yml --ref <branch> `
  -f wpt=true -f profile=checked-release
```

Full matrix (Linux 20 + Windows 5 + everything else):

```powershell
gh workflow run main.yml --ref <branch>
```

WPT only, both platforms (recommended for branch validation; avoids `Lint` and
`fail-fast` cancellation):

```powershell
gh workflow run wpt.yml --ref <branch> -f platform=both -f number-of-wpt-chunks=20
```

Direct dispatches produce the artifacts but **do not** run the evidence gate
(the gate lives in `Main`). Use them to create evidence, then read the artifacts
in §4.

## 4. Reading the reports

### 4.1 Live pass rate (`wpt-live-report-*`)

The Markdown/JSON report answers: *of the tests that actually ran for this SHA,
how many assertions passed?* Check, in order:

1. **Revision** — must equal the run's merge commit (`github.sha`). The tool
   refuses mixed revisions; if it errors, the artifact mixes commits.
2. **Artifact name** in the header — `wpt-full-logs-linux` or
   `wpt-full-logs-windows`. Linux-only evidence is never Windows evidence.
3. **Assertion pass rate** — `passed / (passed + failed)`. This is the honest
   number for the executed subset.
4. **Harness result rate** — `OK / total` `test_end` statuses. Keep it separate
   from the assertion rate: harness `OK` can still contain failing assertions.
5. **Unexpected statuses** — `TIMEOUT`, `CRASH`, `ERROR` are failures. `SKIP`
   and `NOTRUN` are **not** passes.

`SKIP`-heavy runs are expected here (the measured PR run was 1,854 SKIP of
2,079 executed). Never present the harness `OK` count as "conformance".

### 4.2 Scope report (`wpt-scope-report-linux`)

The report answers: *how much of the declared suite did the run touch?* The
measured funnel (run `48040802934`) was:

| Stage | Count |
|---|---:|
| Declared (`suite_start`) | 60,054 |
| Excluded by `include.ini` | **0** |
| Started (`test_start`) | 2,079 |
| Left in a runner queue (distinct URLs) | 31,702 |
| Declared but neither started nor queued | 26,273 |

`include.ini` is **not** the filter in the measured run; the dominant loss is
runner queue drops. "0 unexpected" therefore describes ~2,080 tests, not 60,054.
See `docs/embedding/WPT_COVERAGE_SCOPE.md` for the full analysis.

The executed total (~2,080) was roughly constant across a 20-chunk and a 4-chunk
run, so the chunk count changes wall-clock time, not coverage. Do not infer
coverage from the number of chunks.

## 5. When the evidence gate fails

The error is `MISSING required WPT evidence` with a list of artifact names. Work
through these in order:

1. **Look at the run's artifacts.** Open the run and list its artifacts; do not
   trust the job name. A report job can succeed while its upload was skipped.
2. **Did the WPT job fail before uploading?** Build failure, runner outage, or
   a crash in `mach test-wpt` means the logs never reached the report job.
3. **Was the report job cancelled?** The live/scope steps use
   `!cancelled() && !inputs.wpt-sync-from-upstream`; a cancelled run does not
   publish.
4. **Is the artifact expired?** The gate ignores expired artifacts. Re-run the
   workflow instead of widening the gate.
5. **Does the event match?** On `pull_request` only the Linux pair is required.
   A missing `wpt-live-report-windows` on a PR is expected and must not be
   "fixed" by loosening the gate.
6. **Token/API error (exit 2)?** The gate needs `GH_TOKEN`/`GITHUB_TOKEN` with
   `actions: read`. That permission is declared on the job in `main.yml`.
7. **Artifacts lagging?** Artifact metadata can take a few seconds to appear
   after the report job finishes. If the WPT and report jobs are green and the
   artifacts are visible in the UI, re-run only the `WPT Evidence Gate` job.

Do not make a red gate green by adding `continue-on-error`, `--always-succeed`,
or an expectation edit. A missing artifact means the evidence does not exist.

## 6. Reproduce locally

Download the artifacts, then:

```powershell
# Live pass rate from the per-chunk wptreport JSON
python etc/ci/wpt_pass_rate.py `
  --reports-dir <download>/wpt-full-logs-linux/linux/wptreport `
  --expected-revision <sha> --run-id <run-id> `
  --artifact-name wpt-full-logs-linux `
  --output-markdown wpt-live.md --output-json wpt-live.json

# Declared vs executed scope from the raw logs
python etc/ci/wpt_scope_report.py `
  --logs-dir <download>/wpt-full-logs-linux/linux/raw `
  --include-ini tests/wpt/include.ini

# Static expectations baseline (no live run; do not call this a pass rate)
python etc/ci/wpt_pass_rate.py --meta-dir tests/wpt/meta

# Gate dry-run against a saved artifacts API payload
python etc/ci/check_wpt_evidence.py --repo <owner>/<repo> --run-id <id> `
  --event pull_request --dry-run-json artifacts.json
```

Real `wptreport` files are concatenations of one JSON object per runner restart;
`wpt_pass_rate.py` decodes them value-by-value. `json.load()` on a raw file will
fail with `Extra data`.

## 7. What not to do

- Do not edit `tests/wpt/meta/**` or `tests/wpt/include.ini` to make a gate
  green. Those are the product's expectations, not CI knobs.
- Do not add `--always-succeed` or `continue-on-error` to a verification path.
- Do not treat a skipped Windows job as a passed Windows job.
- Do not present the static `146,706 FAIL` expectation count as a live pass
  rate, or the ~2,080-test subset as full-suite conformance.
- Do not add `checks: write` / `pull-requests: write` to a nested reusable
  workflow. This repo's default token is read-only and the callee cannot elevate
  beyond its caller; declaring write caused a `Main` startup failure (run
  `48008257465`). Artifacts and `$GITHUB_STEP_SUMMARY` are the durable evidence.

## 8. Cost

| Run | WPT work |
|---|---|
| PR | Linux only, 4 chunks (one `JobConfig`, unit tests in the same job) |
| `main` / merge queue / `Main` dispatch | Linux 20 chunks + Windows 5 chunks |
| Direct `Linux` / `Windows` dispatch | caller's `wpt` + chunk choice (Linux) or 5 chunks (Windows) |

`linux-pr` is deliberately a single `JobConfig`: `JobConfig.merge()` keeps
`max(chunks)`, so a separate smoke entry would silently inherit the 20-chunk
main configuration.

## 9. Current limitations

- **Ruleset (P5.4).** The `main-wpt-gate` ruleset is active and requires the
  `WPT Evidence Gate` context on `refs/heads/main`.
- **Windows WPT is new and unstable.** `main` run `48605177760` executed all five chunks but
  `WPT (1)` and `WPT (2)` failed; dispatch `48019398340` failed `WPT (1)`, `WPT (2)`,
  `WPT (4)`. Per-chunk results move between runs, so keep every failed chunk out of any
  "passed" claim and treat the platform as measured-but-red.
- **The default run is a subset.** ~2,080 of 60,054 declared tests execute. The
  gate proves per-SHA artifacts exist; it does not prove full-suite conformance.
- **Runner queue drops are unexplained.** ~31,700 declared tests are dropped
  before they start. Fixing that, not expanding `include.ini`, is the way to
  raise coverage.

## 10. Source map

| Concern | File |
|---|---|
| Plan and tracker | `docs/embedding/WPT_CI_GATING_PLAN.md` |
| Measured scope | `docs/embedding/WPT_COVERAGE_SCOPE.md` |
| Audit evidence | `docs/embedding/AUDIT_2026-12-08.md` |
| Static baseline | `docs/embedding/WPT_CONFORMANCE_BASELINE.md` |
| Trigger/decision | `.github/workflows/main.yml`, `python/servo/try_parser.py` |
| Linux WPT + reports | `.github/workflows/linux-wpt.yml` |
| Windows WPT + reports | `.github/workflows/windows-wpt.yml` |
| Targeted WPT dispatch (P9.1) | `.github/workflows/wpt.yml` |
| Evidence gate | `etc/ci/check_wpt_evidence.py` |
| Live pass rate | `etc/ci/wpt_pass_rate.py` |
| Scope report | `etc/ci/wpt_scope_report.py` |
| Tests | `etc/ci/tests/` |
