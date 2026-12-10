# Servo WPT CI Gating & Conformance Evidence — Detailed Execution Plan

Status: **Plan (ready for execution)** · Date: 2026-12-08 · Repository: `peter14l/servo`
Base branch: `main` · Work branch: `wpt-ci-gating` · Current local branch: `private-search-isolation`
Current local HEAD: `059ce4f5783527b70d3c57080b649ddf71b64139`

This document is the executable follow-up to the 2026-12-08 audit addendum. It turns the
WPT/CI findings into small, ordered, verifiable changes that an AI coding session can
implement, test, and hand back with evidence.

**Scope:** conformance evidence and CI gating only — WPT coverage on PRs, Windows WPT,
live pass-rate publication, an evidence/freshness gate, the inclusion-filter diagnostic,
and the documentation reconciliation.

**Out of scope:** fixing web-platform test failures; editing `tests/wpt/meta` expectations;
the broader engine-parity work (sandbox, process isolation, GC, Windows compat hacks,
DRM, accessibility). Those remain in the main audit and are listed in §13 as follow-on
work. This plan must not be used to claim browser-class conformance.

---

## 0. How an AI session executes this plan

Follow this loop exactly. Do not skip steps.

1. Read §2 (non-negotiable rules) and §6 (progress tracker) before touching anything.
2. Find the first ticket in §7 whose **tracker state is `NOT_RUN`** and whose **dependencies
   are `DONE` or `PASSED`**. Prefer the lowest phase number.
3. Mark that ticket `IN_PROGRESS` in the tracker. Record the start time and branch.
4. Read every file listed under **Files** for that ticket. Read only those files plus the
   immediate call sites; do not refactor nearby code.
5. Apply exactly the **Change** described. If the repository has drifted and the described
   anchor no longer exists, stop and mark the ticket `BLOCKED` with the drift details.
6. Run the **Verify** commands. If a command cannot run in this environment, record
   `NOT_RUN` for that command and explain why; do not claim it passed.
7. Commit with a Conventional Commit message (for example
   `ci(wpt): run Linux WPT smoke gate on pull requests`).
8. Mark the ticket `DONE` (implementation committed) — **not** `PASSED`. `PASSED` requires
   CI evidence with a run ID.
9. Push the branch and open/update the PR. After CI, update the tracker to `PASSED` with
   the run ID, job name, SHA, and artifact name, or `FAILED` with the failing job/log.
10. Never mark a gate `PASSED` because a job was skipped. A skipped WPT job is `NOT_RUN`.
11. Stop at each **human gate** (G0–G4 in §10). Do not merge to `main` or force-push.

### Evidence format for the tracker

Use this one-line format in the **Evidence** column:

```
run=<run-id> job=<job-name> sha=<sha> artifact=<artifact-name> result=<PASSED|FAILED>
```

For local-only evidence:

```
local=<command> output=<short result> sha=<sha>
```

---

## 1. Objective, success criteria, and non-goals

### 1.1 Problem being solved

The 2026-12-08 audit established:

- The latest push (`059ce4f5`, 2026-12-03) ran **only** `Native Windows Browser Build`
  (`47110379921`). It did **not** run WPT.
- The last WPT run (`46137178832`, 2026-11-28) was a manual `Main` dispatch on
  `9e666375`, **23 commits behind** current HEAD, and was **Linux only**.
- The Linux run recorded **2,080** results: 1,854 `SKIP`, 225 `OK`, 1 `TIMEOUT`;
  **0 unexpected**. That is an inclusion-filtered subset, not a full-suite pass rate.
- **Windows WPT has no execution evidence.** `windows.yml` gates the `wpt` job on
  `inputs.wpt`, the `full` preset never sets it, and `Windows WPT Tests` has zero
  standalone runs.
- There is no CI gate that fails when a `main` commit has no WPT evidence on that SHA,
  and no published per-platform live pass rate.
- `tests/wpt/include.ini` (root `skip: true`, selected directories re-enabled) explains
  why only ~104 of ~3,003 declared tests per chunk execute; this is not documented in
  the conformance reports.
- Static expectations in `tests/wpt/meta` (18,774 `.ini`, 146,706 `expected: FAIL`) are
  routinely conflated with live pass rates.

### 1.2 Measurable success criteria

| # | Criterion | How it is proven |
|---|---|---|
| S1 | Every PR runs a Linux WPT smoke gate (4 chunks) and it is required | PR run shows `Linux (Unit Tests, WPT)`; `WPT Evidence Gate` passes for `pull_request` |
| S2 | Every `main` push and merge-queue run executes full Linux WPT (20 chunks) and Windows WPT (5 chunks) | `main` run jobs list contains `Linux WPT` and `Windows / WPT`; artifacts exist |
| S3 | A qualifying run fails if required WPT artifacts are missing | Negative test: `check_wpt_evidence.py` exits 1 on a run missing `wpt-full-logs-windows` |
| S4 | Each WPT run publishes a live pass-rate report pinned to the run SHA | `wpt-live-report-linux` and `wpt-live-report-windows` artifacts; `wpt_pass_rate.py` rejects a revision mismatch |
| S5 | Every `main` commit has WPT evidence on the same SHA | Tracker records run ID + SHA for each main push; audit cites them |
| S6 | Static expectations and live execution are clearly separated in docs | `WPT_CONFORMANCE_BASELINE.md`, `PRODUCTION_REPORT.md`, `PRODUCTION_READINESS.md` updated |
| S7 | The declared-vs-executed gap is measured and explained | `wpt-scope-report-linux` artifact + `docs/embedding/WPT_COVERAGE_SCOPE.md` |
| S8 | The current branch is validated with WPT | A targeted `WPT` run on `private-search-isolation` (or a PR/main run after merging) is recorded |

### 1.3 Non-goals

- Do not fix WPT failures in this plan. Reducing `146,706` static `FAIL` expectations is a
  multi-year, funded-team effort and is not an "agent session" task.
- Do not change `tests/wpt/meta/**` to make a gate green.
- Do not change `tests/wpt/include.ini` scope in this plan. Phase 6 measures it first; any
  expansion is a separate, human-approved decision.
- Do not add Windows/Android/macOS WPT variants beyond Windows in this plan (see §13).
- Do not run WPT on every push to every branch. PR + `main` + merge queue + an on-demand
  `WPT` workflow is the cost-controlled design.

---

## 2. Non-negotiable rules

These rules override convenience. A ticket that violates them is `FAILED`.

1. **Honest states.** Use only `NOT_RUN`, `IN_PROGRESS`, `DONE`, `PASSED`, `FAILED`,
   `BLOCKED`, `NOT_CONFIRMED`. `DONE` means "committed", not "verified".
2. **No masking.** Never add `--always-succeed` to a verification run. It is permitted
   only for the scheduled `wpt-sync-from-upstream` workflow. Never add
   `continue-on-error: true` to the WPT test job or the evidence gate.
3. **No expectation edits.** Do not edit `tests/wpt/meta/**` or `tests/wpt/include.ini`
   to make CI green. If a test is genuinely wrong, file an issue; do not silence it.
4. **Per-SHA evidence.** A WPT result is evidence only for the commit recorded in
   `run_info.revision`. A result from another SHA is `NOT_RUN` for the current SHA.
5. **Platform honesty.** Linux-only evidence never counts as Windows evidence. A skipped
   Windows job is `NOT_RUN`, not `PASSED`.
6. **Scope honesty.** An inclusion-filtered subset is never reported as a full-suite pass
   rate. Always state the declared/executed counts.
7. **Secrets.** Never print tokens. Use `GH_TOKEN`/`GITHUB_TOKEN` env vars; do not echo them.
8. **Git safety.** Do not force-push `main`. Do not commit `graphify-out/` unless the task
   is graph regeneration. After code changes, run `graphify update .` per project rules.
9. **Small commits.** One ticket per commit where possible. Conventional Commits
   (`ci(wpt):`, `docs(wpt):`, `test(wpt):`, `feat(wpt):`).
10. **Stop on drift.** If a file anchor in this plan no longer matches the repository, stop
    and mark the ticket `BLOCKED`; do not improvise a broad refactor.

---

## 3. Current-state evidence snapshot

Recorded 2026-12-08. These are facts, not projections.

| Fact | Value | Source |
|---|---|---|
| Local / remote branch HEAD | `059ce4f5783527b70d3c57080b649ddf71b64139` | `git rev-parse HEAD`; GitHub API |
| HEAD commit time | 2026-12-03T12:53:58Z | GitHub API |
| HEAD push time | 2026-12-03T12:55:14Z | GitHub push event |
| Latest push workflow | `Native Windows Browser Build` (`windows-browser.yml`) | Actions run `47110379921` |
| Latest push jobs | 1 job: `Build Native Windows Browser (x86_64)` — success | run `47110379921` |
| Latest push WPT | **None** | run `47110379921` job list |
| Last WPT run | `Main` workflow dispatch `46137178832` | 2026-11-28T10:52:03Z |
| Last WPT commit | `9e666375dcec012103d7367296e1d223af14d2be` | `wptreport/*.json` `run_info.revision` |
| Distance from HEAD | **23 commits behind** | `git merge-base --is-ancestor 9e666375 HEAD` |
| Last WPT platform | Linux only | Windows WPT job skipped |
| Last WPT dispatch | `python ./python/servo/try_parser.py fail-fast full` | run log |
| Last WPT results | 2,080 recorded: 1,854 `SKIP`, 225 `OK`, 1 `TIMEOUT` | 20 `wptreport/*.json` |
| Last WPT subtests | 3,312 `PASS`, 352 `FAIL`, 103 `ERROR` | same |
| Last WPT unexpected | **0** | filtered logs; run log `Filtering 0 unexpected results` |
| Declared vs executed | ~3,003 declared/chunk, ~104 executed/chunk | raw logs `suite_start` vs `test_start` |
| Static expectations | 18,774 `.ini`; 146,706 `FAIL`; 2,609 `ERROR`; 2,388 `TIMEOUT`; 2,473 `NOTRUN`; 32 `CRASH`; 0 `expected: SKIP` | `tests/wpt/meta` recount |
| Inclusion manifest | root `skip: true`; ~109 top-level dirs enabled; 164 sections total | `tests/wpt/include.ini` |
| PR CI today | `linux-unit-tests lint` — no WPT | `.github/workflows/main.yml:39` |
| Main push CI today | `full macos-arm-capi bencher production-bencher coverage` — `full` has no `windows-wpt` | `.github/workflows/main.yml:39`; `try_parser.py:235-241` |
| Windows WPT today | `windows.yml` job `if: inputs.wpt`; `full` never sets it | `.github/workflows/windows.yml:282-289` |
| `Windows WPT Tests` standalone runs | **0** | Actions workflow history |
| Linux live pass-rate publication | **None** | `linux-wpt.yml` report job only aggregates unexpected results |
| Windows `wptreport` JSON | **Not produced** | `windows-wpt.yml` has no `--log-wptreport` |

---

## 4. Target-state architecture

### 4.1 Trigger matrix

| Trigger | Jobs that run | WPT scope | Required WPT evidence |
|---|---|---|---|
| `pull_request` | `Linux (Unit Tests, WPT)` + `Lint` | Linux, 4 chunks, inclusion set | `wpt-full-logs-linux`, `wpt-live-report-linux` |
| `push` to `main` | `full` matrix | Linux 20 chunks + Windows 5 chunks | Linux + Windows logs and live reports |
| `merge_group` | `full` matrix | Linux 20 chunks + Windows 5 chunks | Linux + Windows logs and live reports |
| `workflow_dispatch` of `Main` | `fail-fast full` | Linux 20 chunks + Windows 5 chunks | Linux + Windows logs and live reports |
| `workflow_dispatch` of `WPT` (new) | Linux and/or Windows build + WPT | caller chooses chunks/args | logs + live reports (no evidence gate) |
| Scheduled WPT import | Linux `wpt-sync-from-upstream` | sync run; `--always-succeed` allowed | not a verification run |

### 4.2 Artifact contract

| Artifact | Produced by | Contents | Consumed by |
|---|---|---|---|
| `wpt-full-logs-linux` | `linux-wpt.yml` report job (merged) | `linux/raw/*.log`, `linux/wptreport/*.json` | pass-rate + scope report + evidence gate |
| `wpt-filtered-logs-linux` | `linux-wpt.yml` report job (merged) | filtered logs/JSON | unexpected-results report |
| `stable-unexpected-results-linux` | `linux-wpt.yml` report job | aggregated filtered log | audit |
| `wpt-live-report-linux` | `linux-wpt.yml` report job | `wpt-live-linux.{md,json}` | evidence gate, docs |
| `wpt-scope-report-linux` | `linux-wpt.yml` report job | `wpt-scope-linux.{md,json}` | scope decision |
| `wpt-full-logs-windows` | `windows-wpt.yml` report job (merged) | `windows/raw` equivalent logs, `windows/wptreport/*.json` | pass-rate + evidence gate |
| `wpt-live-report-windows` | `windows-wpt.yml` report job | `wpt-live-windows.{md,json}` | evidence gate, docs |
| `stable-unexpected-results-windows` | `windows-wpt.yml` report job | aggregated filtered log | audit |

### 4.3 End-to-end flow

```
PR opened/synchronized
  └─ Main / decision: "linux-pr lint"
       ├─ Linux (Unit Tests, WPT): build once, unit tests, 4-chunk WPT
       │    └─ linux-wpt report: wpt-full-logs-linux, wpt-live-report-linux
       ├─ Lint
       └─ WPT Evidence Gate: require Linux artifacts

main push / merge_group / Main dispatch
  └─ Main / decision: "fail-fast full" (or push string)
       ├─ Linux (Unit Tests, WPT): 20-chunk WPT
       │    └─ linux-wpt report: logs + live pass rate + scope report
       ├─ Windows (Unit Tests, Build libservo, WPT, C API): 5-chunk WPT
       │    └─ windows-wpt report: logs + live pass rate
       ├─ macOS / Android / OpenHarmony / lint / capi / bencher
       └─ WPT Evidence Gate: require Linux + Windows artifacts
```

### 4.4 Design principles

- **Build once per platform.** WPT reuses the platform build artifact; no second build.
- **Smoke ≠ pass.** PR smoke is a sample of the configured inclusion set; it is not a
  conformance percentage. The docs must say so.
- **Evidence per SHA.** `wpt_pass_rate.py --expected-revision` refuses mixed revisions.
- **Gate on artifacts, not job names.** Job names can change; artifacts are the contract.
- **Do not expand scope silently.** `include.ini` is measured before it is changed.

---

## 5. Decision log

| ID | Decision | Chosen option | Rationale | Rejected alternative |
|---|---|---|---|---|
| D1 | PR WPT scope | **Linux 4-chunk smoke** via a single `linux-pr` job (unit tests + WPT) | Catches engine regressions without 20 chunks per PR; one build | Full 20-chunk WPT on every PR (too expensive); no PR WPT (current gap) |
| D2 | How to add PR WPT without inflating chunks | **One `JobConfig`** (`linux-pr`) with `wpt=True`, `unit_tests=True`, `number_of_wpt_chunks=4` | `JobConfig.merge` takes `max(chunks)`, so a separate `linux-wpt-smoke` preset would merge with unit tests and become 20 chunks | `linux-wpt-smoke` preset (merge bug) |
| D3 | Windows WPT default chunks | **Keep 5** (hardcoded in `windows-wpt.yml`), make configurable later | Smallest change; proven matrix shape (5 runners); avoids changing three workflows now | 20 chunks on Windows immediately (cost/time risk) |
| D4 | Freshness enforcement | **In-run artifact gate** (`wpt-evidence` job in `main.yml`) + optional scheduled drift check | Proves the run itself produced evidence; no API lookback race | Only a scheduled API lookback (does not block the run) |
| D5 | Live pass-rate publication | **CI artifacts + job summary** initially; commit/dashboard later | No new service or secrets; artifacts are immutable per run | Committing a generated doc on every run (noise) |
| D6 | Inclusion-filter handling | **Measure first** (Phase 6), decide expansion separately | Avoid a multi-hour CI explosion and expectation churn | Immediately expanding `include.ini` |
| D7 | Branch base | **`wpt-ci-gating` from `main`** | CI changes are orthogonal to the 63-commit Windows branch; keep review small | Branch from `private-search-isolation` (mixes compat work with CI) |
| D8 | Targeted branch validation | **New `WPT` workflow** (optional but recommended) | Runs only WPT on any branch without the full matrix | Dispatching `Main` full matrix on the branch (slow, unrelated failures) |
| D9 | Reporting permissions | Add explicit `permissions:` to WPT report jobs | Fork-safe; `checks: write` / `pull-requests: write` for reports | Rely on repository defaults (fails in forks) |

---

## 6. Integrated progress tracker

### 6.1 State legend

| State | Meaning |
|---|---|
| `NOT_RUN` | No work attempted yet. Default. |
| `IN_PROGRESS` | Work started; not committed. |
| `DONE` | Implementation committed; not CI-verified. |
| `PASSED` | CI evidence recorded (run ID + SHA + artifact). |
| `FAILED` | Verification failed; fix required. |
| `BLOCKED` | Cannot proceed without a human decision, permission, or hardware. |
| `NOT_CONFIRMED` | Gate exists but has no passing evidence yet. |

### 6.2 Progress summary

| Phase | Tickets | Required | DONE | PASSED | IN_PROGRESS | NOT_RUN | FAILED | BLOCKED |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| 0 — Baseline & docs scaffold | 5 | 5 | 0 | 5 | 0 | 0 | 0 | 0 |
| 1 — Parser & matrix | 4 | 4 | 0 | 4 | 0 | 0 | 0 | 0 |
| 2 — PR/push triggers | 3 | 2 | 0 | 1 | 0 | 1 | 0 | 1 |
| 3 — Windows WPT | 4 | 3 | 0 | 3 | 0 | 1 | 0 | 0 |
| 4 — Live pass rate | 3 | 2 | 0 | 2 | 0 | 1 | 0 | 0 |
| 5 — Evidence gate | 4 | 3 | 0 | 3 | 0 | 1 | 0 | 0 |
| 6 — Scope diagnostic | 4 | 4 | 0 | 3 | 0 | 0 | 0 | 1 |
| 7 — Documentation | 5 | 5 | 0 | 5 | 0 | 0 | 0 | 0 |
| 8 — Validation & rollout | 5 | 5 | 0 | 3 | 0 | 2 | 0 | 0 |
| 9 — Optional hardening | 4 | 0 | 1 | 0 | 0 | 3 | 0 | 0 |
| **Total** | **41** | **33** | **1** | **29** | **0** | **9** | **0** | **2** |

### 6.3 Canonical ticket tracker

Update the `State` and `Evidence` columns in place. Do not delete rows. This table is
the only authoritative state: the `- **State:**` lines in the §7 ticket descriptions
record each ticket's state when it was written and are deliberately not maintained.

| ID | Work item | Depends on | Required | State | Evidence / notes |
|---|---|---|---|---|---|
| P0.0 | Write this plan | — | yes | `PASSED` | `docs/embedding/WPT_CI_GATING_PLAN.md` (doc-only) |
| P0.1 | Create `wpt-ci-gating` from `origin/main` | P0.0 | yes | `PASSED` | `local=git switch -c wpt-ci-gating origin/main` → `8d6b1cf0e639` (doc-only) |
| P0.2 | Record baseline SHAs / runs | P0.1 | yes | `PASSED` | `local=gh run view 47110379921/46137178832/45657967358` → §10 of the addendum (doc-only) |
| P0.3 | Regenerate static WPT baseline | P0.1 | yes | `PASSED` | `local=python etc/ci/wpt_pass_rate.py --meta-dir tests/wpt/meta` → 18,774 files / 154,588 entries (doc-only) |
| P0.4 | Write audit addendum doc | P0.2 | yes | `PASSED` | `docs/embedding/AUDIT_2026-12-08.md` (doc-only) |
| P1.1 | Add `linux-pr` preset | P0.1 | yes | `PASSED` | `local=python python/servo/try_parser.py linux-pr` → 1 job, chunks=4 |
| P1.2 | Add `windows-wpt` to `full` | P1.1 | yes | `PASSED` | `local=...try_parser.py full` → 6 jobs, Windows `wpt=true` |
| P1.3 | Update parser unit tests | P1.1, P1.2 | yes | `PASSED` | `local=python -m unittest servo.try_parser -v` → 11 tests OK |
| P1.4 | Verify parser output | P1.3 | yes | `PASSED` | same two commands; outputs recorded above |
| P2.1 | PR trigger runs `linux-pr lint` | P1.4 | yes | `PASSED` | committed `bf5ea61ca83`; final PR run `48040802934` (head `1d2ac3832b1`) ran the 4-chunk smoke, live report and gate — all green |
| P2.2 | Verify main push includes Windows WPT | P1.4 | yes | `BLOCKED` | needs a `main` push after G2; no main run contains these changes yet |
| P2.3 | Optional docs-only PR skip | P2.1 | no | `NOT_RUN` | deferred (P2.3 recommendation) |
| P3.1 | Windows WPT emits `wptreport` JSON | P0.1 | yes | `PASSED` | committed `3862435a5b2`; final Windows dispatch run `48019398340` (rev `0c8502a51ae129369122a58620f77c43b381c106`) emitted 8 report objects; chunks 1/2/4 failed, 3/5 passed |
| P3.2 | Windows report parity + live pass rate | P3.1 | yes | `PASSED` | implements P4.2 in the same commit; final Windows dispatch run `48019398340` computed the live pass rate from artifact `wpt-full-logs-windows` (88.49%) |
| P3.3 | Report jobs run under the read-only default token | P3.2 | yes | `PASSED` | workflow-level `permissions` removed after GitHub rejected the nested call (run `48008257465`, `startup_failure`); run `48040802934` `Process WPT Results` succeeded under the read-only default token and uploaded `stable-unexpected-results-linux`, `wpt-live-report-linux`, `wpt-scope-report-linux` |
| P3.4 | Optional Windows chunk configurability | P3.2 | no | `NOT_RUN` | deferred until Windows WPT is stable at 5 chunks |
| P4.1 | Linux live pass-rate publication | P0.1 | yes | `PASSED` | final PR run `48040802934` (artifact `wpt-live-report-linux`) → assertion rate 88.37% (3,313/3,749); harness OK 224/2,079 (10.77%) |
| P4.2 | Windows live pass-rate publication | P3.1 | yes | `PASSED` | final Windows dispatch run `48019398340` (artifact `wpt-full-logs-windows`) → assertion rate 88.49% (3,405/3,848); harness OK 228/2,083 (10.95%) |
| P4.3 | Optional dashboard / committed report | P4.1, P4.2 | no | `NOT_RUN` | deferred |
| P5.1 | Add `check_wpt_evidence.py` | P0.1 | yes | `PASSED` | stdlib script + 4 unit tests; the script ran in `WPT Evidence Gate` (success) on run `48040802934`; earlier live check against run `47908120986` correctly reported the missing `wpt-live-report-linux` |
| P5.2 | Add `wpt-evidence` gate to `main.yml` | P4.1, P4.2, P5.1 | yes | `PASSED` | job `WPT Evidence Gate`, `needs: [build]`, `if: always()`; succeeded on final PR run `48040802934` with all required artifacts present |
| P5.3 | Optional scheduled freshness check | P5.2 | no | `NOT_RUN` | deferred |
| P5.4 | Enable `main` ruleset requiring the WPT gate | P5.2 | yes | `PASSED` | ruleset `main-wpt-gate` created (id 29008057, active, requires `WPT Evidence Gate` on `refs/heads/main`); created after the gate passed on run `48028396625`, and the gate passed again on final head run `48040802934` |
| P6.1 | Add `wpt_scope_report.py` | P0.1 | yes | `PASSED` | distinct drop URLs + `include.ini` inheritance + 5 unit tests; produced `wpt-scope-report-linux` in run `48040802934` |
| P6.2 | Wire scope report into Linux WPT | P6.1, P4.1 | yes | `PASSED` | final PR run `48040802934` produced `wpt-scope-report-linux` (declared 60,054 / started 2,079 / dropped 31,702) |
| P6.3 | Write `WPT_COVERAGE_SCOPE.md` | P6.2 | yes | `PASSED` | final PR run `48040802934` artifact `wpt-scope-report-linux` → 60,054 declared / 0 excluded / 2,079 started / 31,702 dropped (doc-only) |
| P6.4 | Human decision on `include.ini` scope | P6.3 | yes | `BLOCKED` | human gate; recommendation in the doc: keep current scope, investigate queue drops first |
| P7.1 | Update `WPT_CONFORMANCE_BASELINE.md` | P6.3, P8.3 | yes | `PASSED` | additive "Live execution status" section now carries the `main` run `48605177760` numbers (Linux 20 chunks, 88.21% of 3,860 assertions; Windows 5 chunks, 88.59% of 3,822) and keeps the PR-only numbers as pre-merge history (doc-only) |
| P7.2 | Update `PRODUCTION_REPORT.md` | P8.3 | yes | `PASSED` | additive "WPT & CI status" section + W1.1/W1.2 and §2.2 updates; `main` fields filled from run `48605177760`; no C API/W5 edits (doc-only) |
| P7.3 | Update `PRODUCTION_READINESS.md` | P8.3 | yes | `PASSED` | additive C1 evidence row now cites the `main` run; keeps ★★☆☆☆ and does not upgrade C1 (doc-only) |
| P7.4 | Update `BROWSERD_PUBLIC_RELEASE_TRACKER.md` | P8.3 | yes | `PASSED` | self-contained note under REL-0, additive only (no renumber/reflow) (doc-only) |
| P7.5 | Write `WPT_CI_GATING.md` operator guide | P5.2, P6.2 | yes | `PASSED` | `local=docs/embedding/WPT_CI_GATING.md` — triggers, artifacts, gate failure playbook, local repro, cost, limits (doc-only) |
| P8.1 | Local verification suite | P2.1, P3.2, P4.1, P5.1, P6.1 | yes | `PASSED` | `local=unittest servo.try_parser` 11 OK; `local=unittest discover etc/ci/tests` 13 OK; parser `full`/`linux-pr` matrices correct; YAML parse OK; `git diff --check` clean; static recount exit 0 |
| P8.2 | PR verification (smoke + gate) | P8.1 | yes | `PASSED` | final PR run `48040802934`: 4/4 WPT chunks success, `Process WPT Results` success, `WPT Evidence Gate` success; run red only on pre-existing `Lint` + `Result` |
| P8.3 | `main` verification (full + Windows) | P8.2 | yes | `PASSED` | `run=48605177760 attempt=2 sha=1385acbd8e733609edfee3efebd2c546b67b5a47` — Linux WPT 20/20 chunks success (`wpt-full-logs-linux`, `wpt-live-report-linux`, 88.21% of 3,860 assertions); Windows WPT 5/5 chunks executed (`wpt-full-logs-windows`, `wpt-live-report-windows`, 88.59% of 3,822) with chunks 1 and 2 failing their tests (measured conformance, not skipped); `WPT Evidence Gate` success; attempt 1 Windows build aborted in the pre-existing ccache `unzip` step and was re-run, not bypassed |
| P8.4 | Validate `private-search-isolation` | P8.3 | yes | `NOT_RUN` | depends on P8.3 |
| P8.5 | Audit close-out / tracker finalization | P8.4 | yes | `NOT_RUN` | |
| P9.1 | Add targeted `WPT` workflow | P8.1 | no | `DONE` | `.github/workflows/wpt.yml` added from Appendix B.4; pulled ahead of its "after P8.5" slot because `workflow_dispatch` runs `fail-fast full`, which cancels the whole matrix when the pre-existing `Lint` fails and so blocked P8.4; live acceptance is the P8.4 dispatch |
| P9.2 | Add macOS WPT to `full` | P8.3 | no | `NOT_RUN` | |
| P9.3 | Nightly / every-push WPT | P8.3 | no | `NOT_RUN` | |
| P9.4 | Persistent pass-rate dashboard | P4.3 | no | `NOT_RUN` | |

### 6.4 Tracker change log

Append one row per state change. Do not rewrite history.

| Date | Ticket | From → To | Run / commit | Note |
|---|---|---|---|---|
| 2026-12-08 | P0.0 | — → `DONE` | — | Plan written |
| 2026-12-08 | P5.4 | added | — | New required ticket: `main` ruleset (main is currently unprotected) |
| 2026-12-08 | P7.2, P7.4 | scope note | — | Target files are also modified on `private-search-isolation`; see reconciliation note |
| 2026-12-08 | P0.0 | `DONE` → `PASSED` | `local=docs review` | Doc-only |
| 2026-12-08 | P0.1 | — → `PASSED` | `8d6b1cf0e639` | Branch `wpt-ci-gating` created from `origin/main`; graphify dirty state stashed as `pre-wpt-ci-gating graphify dirty` |
| 2026-12-08 | P0.2 | — → `PASSED` | runs `47110379921`, `46137178832`, `45657967358` | Baseline frozen in `AUDIT_2026-12-08.md` §10 |
| 2026-12-08 | P0.3 | — → `PASSED` | `local=wpt_pass_rate.py` | 18,774 files / 154,588 entries; `wpt_baseline.json` refreshed; hand-written CHIPS + regeneration sections preserved |
| 2026-12-08 | P0.4 | — → `PASSED` | `docs/embedding/AUDIT_2026-12-08.md` | Includes new findings: branch has zero WPT runs; published 88.37% is `webdriver`-dominated; `Fuzzing` red on main is pre-existing |
| 2026-12-08 | P1.1–P1.4 | — → `PASSED` | `e724c472`, `1fd2d1a5`, `1e7c33f6`, `bf5ea61c` | Parser tests 11/11 OK; `linux-pr` = 1 job @ 4 chunks; `full` = 6 jobs, Windows WPT on |
| 2026-12-08 | P2.1 | — → `DONE` | `bf5ea61ca83` | `pull_request` decision now `linux-pr lint`; CI evidence pending |
| 2026-12-08 | P3.1–P3.3 | `NOT_RUN` → `DONE` | working tree | Windows `wptreport`, report parity, live rate, explicit permissions |
| 2026-12-08 | P4.1, P4.2 | `NOT_RUN` → `DONE` | working tree | Linux + Windows live pass-rate artifacts wired |
| 2026-12-08 | P5.1, P5.2 | `NOT_RUN` → `DONE` | working tree | Gate script + unit tests; `WPT Evidence Gate` job in `main.yml` |
| 2026-12-08 | P6.1, P6.2 | `NOT_RUN` → `DONE` | working tree | Scope tool + Linux artifact/summary |
| 2026-12-08 | P6.3 | `NOT_RUN` → `PASSED` | `local=wpt_scope_report.py` | Doc-only; measured 60,054 declared / 0 excluded / 2,079 started / 31,702 dropped; corrects the `include.ini` premise in `AUDIT_2026-12-08.md` |
| 2026-12-08 | P2.2 | `NOT_RUN` → `BLOCKED` | — | Requires a `main` push after G2 |
| 2026-12-08 | P6.4 | `NOT_RUN` → `BLOCKED` | — | Human decision (G2); recommendation is to keep current scope |
| 2026-12-08 | P8.1 | `NOT_RUN` → `PASSED` | `local` | Parser 11/11, CI helpers 13/13, YAML OK, `git diff --check` clean, static recount exit 0; `actionlint` unavailable |
| 2026-12-08 | P3.3 | `DONE` → fix | run `48008257465` | `Main` `startup_failure`: callee requested `actions: read, checks: write, pull-requests: write`, caller allowed `none`; workflow-level permissions removed. `WPT Export` also failed startup, but pre-existing (`pull_request_target` repo policy), unrelated |
| 2026-12-08 | P3.3 | fix → `DONE` | working tree | Report artifacts/summary remain; check-run publication is best-effort under the read-only default token |
| 2026-12-08 | P7.5 | `NOT_RUN` → `PASSED` | `local=docs/embedding/WPT_CI_GATING.md` | Doc-only operator guide; no live run required |
| 2026-12-08 | P2.1 | `DONE` → `PASSED` | run `48008844490` job `Linux (Unit Tests, WPT)` sha `bad2de60` artifact `wpt-live-report-linux` | 4/4 WPT chunks success; live pass rate 88.37%; `WPT Evidence Gate` success; run red only on pre-existing `Lint` / `Result` |
| 2026-12-08 | P3.1 | `DONE` → `PASSED` | run `48008952473` (rev `bad2de60`) artifact `wpt-full-logs-windows` | Windows dispatch emitted wptreport JSON (8 report objects aggregated); chunks 1/2/5 failed, 3/4 passed |
| 2026-12-08 | P3.2 | `DONE` → `PASSED` | run `48008952473` artifact `wpt-full-logs-windows` | Windows live pass rate 88.49% (3,406/3,849); harness OK 227/2,082 (10.9%) |
| 2026-12-08 | P4.1 | `DONE` → `PASSED` | run `48008844490` artifact `wpt-live-report-linux` | Linux live pass rate 88.37% (3,313/3,749); harness OK 224/2,079 (10.77%) |
| 2026-12-08 | P4.2 | `DONE` → `PASSED` | run `48008952473` artifact `wpt-full-logs-windows` | Windows live pass rate 88.49% (3,406/3,849) |
| 2026-12-08 | P5.2 | `DONE` → `PASSED` | run `48008844490` | `WPT Evidence Gate` succeeded; required artifacts (`wpt-full-logs-linux`, `wpt-live-report-linux`) present and valid |
| 2026-12-08 | P6.2 | `DONE` → `PASSED` | run `48008844490` artifact `wpt-scope-report-linux` | Scope artifact present; declared 60,054 / started 2,079 / dropped 31,702 |
| 2026-12-08 | P8.2 | `NOT_RUN` → `PASSED` | run `48008844490` | PR smoke + gate green; red-only = pre-existing `Lint` / `Result` |
| 2026-12-08 | P2.1–P8.2 | final-head re-validation | run `48019316697` (Linux), run `48019398340` (Windows) | Final head `0c8502a51ae129369122a58620f77c43b381c106`: `WPT Evidence Gate` PASSED; Linux 4/4 chunks OK, live 88.23%; Windows chunks 1/2/4 FAILED, chunks 3/5 OK, live 88.49%; red-only = pre-existing `Lint` / `Result` |
| 2026-12-08 | P5.4 | `NOT_RUN` → `PASSED` | ruleset 29008057; gate run `48028396625` | `main` ruleset `main-wpt-gate` created (active, requires `WPT Evidence Gate` on `refs/heads/main`); gate passed on final PR head before creation |
| 2026-12-08 | P2.1, P3.1, P3.2, P4.1, P4.2, P5.2, P6.2, P6.3, P8.2 | final-evidence refresh | run `48028396625` (Linux), run `48019398340` (Windows) | Ticket rows re-pointed at final validated runs; Linux live 88.37% (3,313/3,749), Windows live 88.49% (3,405/3,848); gate green |
| 2026-12-08 | P2.1, P4.1, P5.2, P5.4, P6.2, P6.3, P8.2 | head-confirmation | run `48040802934` (head `1d2ac3832b1`, merge `c352e6d2`) | `WPT Evidence Gate` PASSED again on validated head; 4/4 Linux chunks OK, live 88.37% (3,313/3,749), harness OK 224/2,079 (10.77%); artifacts `wpt-full-logs-linux`, `wpt-live-report-linux`, `wpt-scope-report-linux` present; red-only = pre-existing `Lint`/`Result`. Doc-only commits after this run do not change CI behavior and are re-verified by the same gate |
| 2026-12-10 | P3.3 | `DONE` → `PASSED` | run `48040802934` job `Process WPT Results` | Report job succeeded under the read-only default token and uploaded `stable-unexpected-results-linux`, `wpt-live-report-linux`, `wpt-scope-report-linux`; no startup failure |
| 2026-12-10 | P5.1 | `DONE` → `PASSED` | run `48040802934` job `WPT Evidence Gate` | Gate script executed in CI and returned success with all required artifacts; 4 checker unit tests OK locally |
| 2026-12-10 | P6.1 | `DONE` → `PASSED` | run `48040802934` artifact `wpt-scope-report-linux` | Scope report produced 60,054 declared / 0 excluded / 2,079 started / 31,702 queued; 5 unit tests OK locally |
| 2026-12-10 | P7.1–P7.4 | `NOT_RUN` → `DONE` | PR run `48040802934`; Windows dispatch `48019398340` | Additive live-status sections added to `WPT_CONFORMANCE_BASELINE.md`, `PRODUCTION_REPORT.md`, `PRODUCTION_READINESS.md`, `BROWSERD_PUBLIC_RELEASE_TRACKER.md`; each states the `main` full run is `NOT_RUN` pending P8.3/G2 (doc-only) |
| 2026-12-10 | §8 V1–V14 | `NOT_RUN` → measured | local checks + runs above | V1–V5, V8–V11, V13, V14 `PASSED`; V6/V7 `BLOCKED` on G2; V12 `NOT_RUN` pending P8.4 |
| 2026-12-10 | P8.3 | `NOT_RUN` → `BLOCKED` | — | Needs human **G2** approval to merge PR #14; after merge run the `main` full matrix and record Linux 20 + Windows 5 evidence |
| 2026-12-10 | P8.3 | `BLOCKED` → `PASSED` | run `48605177760` attempt 2 (SHA `1385acbd8e733609edfee3efebd2c546b67b5a47`) | Human gate **G2** approved; PR #14 merged as `1385acbd8e73`. Linux WPT 20/20 chunks success, 88.21% of 3,860 assertions. Windows WPT 5/5 chunks executed (chunks 1 and 2 failed their tests, 3/4/5 passed), 88.59% of 3,822 assertions. Both artifact pairs present; `WPT Evidence Gate` success; no WPT job skipped. Attempt 1 aborted in the pre-existing ccache `unzip` step and was re-run, not bypassed |
| 2026-12-10 | P7.1–P7.4 | `DONE` → `PASSED` | run `48605177760` | The `main` run fields the docs were holding open are now filled with real numbers; the docs already separated static expectations from live results and do not upgrade any verdict (doc-only) |
| 2026-12-10 | §8 V6, V7 | `BLOCKED` → `PASSED` | run `48605177760` | `main` executed the Windows WPT matrix and produced `wpt-live-report-windows` at revision `1385acbd8e73` |
| 2026-12-10 | P9.1 | `NOT_RUN` → `DONE` | `.github/workflows/wpt.yml` | Added from Appendix B.4, pulled ahead of its "after P8.5" slot: `workflow_dispatch` runs `fail-fast full`, so the pre-existing `Lint` failure cancelled the entire P8.4 matrix (11 jobs, zero WPT). Live acceptance is the P8.4 dispatch |

### 6.5 Tracker update protocol

1. Edit the row in §6.3; update §6.2 counts to match.
2. Append a §6.4 row with the date, ticket, transition, and evidence.
3. If a ticket is `FAILED`, add the failing job name and a short cause. Do not delete the
   failure; a later fix gets a new row (`FAILED → IN_PROGRESS → DONE → PASSED`).
4. If a ticket is `BLOCKED`, state the exact blocker (permission, human decision, missing
   hardware, upstream change) and the person/role needed.
5. **Doc-only exception.** Tickets whose acceptance is a document or a local computation
   (P0.x, and later P7.x) may go to `PASSED` on `local=<command> output=<result>` evidence,
   because no CI artifact is defined for them. Every code or workflow ticket still requires
   `run=<run-id> job=<job-name> sha=<sha> artifact=<artifact>` evidence. State "(doc-only)"
   in the Evidence column so the distinction is visible at a glance.

---

## 7. Detailed work breakdown

Each ticket is self-contained. The **Files** list is exhaustive for that ticket; do not
edit other files unless the ticket says so.

### Phase 0 — Baseline and documentation scaffold

#### P0.0 — This plan

- **State:** `DONE` · **Depends:** — · **Required:** yes
- **Deliverable:** `docs/embedding/WPT_CI_GATING_PLAN.md` (this file).
- **Acceptance:** The plan is committed; §6 tracker exists; no code changed.

#### P0.1 — Create the work branch

- **State:** `NOT_RUN` · **Depends:** P0.0 · **Required:** yes
- **Goal:** Isolate CI/docs changes from the 63-commit Windows branch.
- **Commands (PowerShell):**
  ```powershell
  git fetch origin main
  git switch -c wpt-ci-gating origin/main
  git status --short
  ```
- **Acceptance:** Branch `wpt-ci-gating` exists and is based on `origin/main`; the only
  dirty files are the expected `graphify-out/` files.
- **Gotchas:** Do not stage `graphify-out/`. If it is dirty, leave it dirty or run
  `git restore graphify-out` only if the user confirms it is disposable. The project
  convention treats dirty graph files as expected; do not commit them in this plan.

#### P0.2 — Record baseline evidence

- **State:** `NOT_RUN` · **Depends:** P0.1 · **Required:** yes
- **Goal:** Freeze the starting point so later claims are auditable.
- **Commands:**
  ```powershell
  git rev-parse HEAD
  gh run list --branch private-search-isolation --limit 10
  gh run view 46137178832 --json jobs,conclusion,headSha,createdAt
  gh run view 47110379921 --json jobs,conclusion,headSha,createdAt
  ```
- **Output:** Append a "Baseline" note to `docs/embedding/AUDIT_2026-12-08.md` (P0.4) with
  the SHAs and run IDs. If `gh` is not authenticated, mark `BLOCKED` with
  `gh auth status` output (tokens redacted).
- **Acceptance:** The audit addendum contains the baseline table; no code changed.

#### P0.3 — Regenerate the static baseline

- **State:** `NOT_RUN` · **Depends:** P0.1 · **Required:** yes
- **Goal:** Make the static recount match the current tree; keep it clearly labeled static.
- **Command:**
  ```powershell
  python etc/ci/wpt_pass_rate.py `
    --meta-dir tests/wpt/meta `
    --output-markdown docs/embedding/WPT_CONFORMANCE_BASELINE.md `
    --output-json docs/embedding/wpt_meta_baseline.json
  ```
- **Acceptance:** The generated file keeps the "static recount, not a live pass rate"
  warning; `tests/wpt/meta/**` is unchanged; `git diff --stat` shows only the two generated
  files.
- **Gotchas:** The generator may change counts (for example 18,753 → 18,774 `.ini`). That is
  expected; record the new counts in the audit addendum. If the generator emits a table with
  an empty status row, do not "fix" it by editing expectations.

#### P0.4 — Write the audit addendum

- **State:** `NOT_RUN` · **Depends:** P0.2 · **Required:** yes
- **Goal:** Persist the 2026-12-08 WPT/CI findings as a citable document.
- **File to create:** `docs/embedding/AUDIT_2026-12-08.md`
- **Content:** Use Appendix D.1 verbatim, then add the P0.2 baseline table.
- **Acceptance:** Document states: latest push had no WPT; last WPT was Linux-only, 23
  commits behind, 2,080 results / 0 unexpected; Windows WPT has no evidence; static
  expectations are not a pass rate.
- **Gotchas:** Do not claim "Servo passes WPT". Do not use the word "conformance" for the
  subset result without the inclusion-filter caveat.

---

### Phase 1 — Parser and matrix changes

#### P1.1 — Add the `linux-pr` preset

- **State:** `NOT_RUN` · **Depends:** P0.1 · **Required:** yes
- **Goal:** A single Linux job that runs unit tests plus a 4-chunk WPT sample on PRs,
  without the `JobConfig.merge` `max(chunks)` inflation.
- **File:** `python/servo/try_parser.py`
- **Change:** Insert at the very top of `handle_preset`, before the `linux-arm` check:

  ```python
  def handle_preset(s: str) -> Optional[JobConfig]:
      s = s.lower()

      # Pull-request gate: unit tests plus a sampled WPT run in one job.
      # This must be checked before the generic "linux" match.
      # Use an exact match: "linux-pr" is a prefix of "linux-production".
      # Keeping it in one JobConfig avoids `merge()` taking max(chunks) and
      # silently turning the smoke run into a 20-chunk full run.
      if s == "linux-pr":
          return JobConfig(
              "Linux PR",
              Workflow.LINUX,
              wpt=True,
              unit_tests=True,
              number_of_wpt_chunks=4,
          )
  ```

- **Why not `linux-wpt-smoke`:** `Config.parse` calls `add_or_merge_job_to_matrix`. The
  existing PR string contains `linux-unit-tests`, whose `JobConfig.number_of_wpt_chunks`
  is 20. `JobConfig.merge` does `max(self.number_of_wpt_chunks, other.number_of_wpt_chunks)`,
  so a separate smoke preset would merge and become 20 chunks. One combined preset avoids
  the merge entirely.
- **Acceptance:** `python python/servo/try_parser.py linux-pr` returns one matrix entry:
  - `workflow: "linux"`
  - `wpt: true`
  - `unit_tests: true`
  - `number_of_wpt_chunks: 4`
  - `name: "Linux (Unit Tests, WPT)"` (the parser's `update_name()` normalizes the name)
- **Verify:**
  ```powershell
  python python/servo/try_parser.py linux-pr
  ```
- **Rollback:** Delete the inserted block.
- **Gotchas:** `handle_modifier` runs after `handle_preset` and calls `update_name()`, so the
  custom `"Linux PR"` name is replaced by `"Linux (Unit Tests, WPT)"`. That is expected;
  the test should assert the normalized name, not `"Linux PR"`.

#### P1.2 — Add `windows-wpt` to the `full` preset

- **State:** `NOT_RUN` · **Depends:** P1.1 · **Required:** yes
- **Goal:** Every `full` run (main push, merge queue, manual dispatch) executes Windows WPT.
- **File:** `python/servo/try_parser.py`
- **Anchor:** In `Config.parse`, the `if word == "full":` block.
- **Change:** Add `"windows-wpt"` to the second `words.extend` list:

  ```python
  if word == "full":
      words.extend(["linux-unit-tests", "windows-unit-tests", "macos-arm-unit-tests"])
      words.extend(["linux-wpt", "windows-wpt", "linux-bencher"])
      words.extend(["android", "ohos", "lint"])
      words.extend(["linux-build-libservo", "windows-build-libservo"])
      words.extend(["linux-capi", "windows-capi"])
      continue
  ```

- **Why this works:** `windows-wpt` resolves to a `Workflow.WINDOWS` config with
  `wpt=True`; its merge-compatibility fields (`workflow`, `profile`, `wpt_args`,
  `build_args`) match the existing `windows-unit-tests` / `windows-build-libservo` /
  `windows-capi` entries, so it merges into one Windows job instead of adding a second
  build. The resulting name is
  `"Windows (Unit Tests, Build libservo, WPT, C API)"`.
- **Acceptance:** `python python/servo/try_parser.py full` returns 6 matrix entries (Linux,
  Windows, MacOS Arm64, Android, OpenHarmony, Lint); the Windows entry has `wpt: true`.
- **Verify:**
  ```powershell
  python python/servo/try_parser.py full
  ```
- **Rollback:** Remove `"windows-wpt"` from the list.
- **Gotchas:** This adds Windows WPT to the `full` preset only. It does not change
  `windows.yml`'s `if: inputs.wpt`; the merge sets that input to true.

#### P1.3 — Update parser unit tests

- **State:** `NOT_RUN` · **Depends:** P1.1, P1.2 · **Required:** yes
- **File:** `python/servo/try_parser.py` (class `TestParser`, after `test_wpt_alias`)
- **Change A:** Update the `test_empty` expected Windows entry:

  ```python
  {
      "name": "Windows (Unit Tests, Build libservo, WPT, C API)",
      "workflow": "windows",
      "wpt": True,
      "profile": "checked-release",
      "unit_tests": True,
      "devtools_tests": False,
      "build_libservo": True,
      "bencher": False,
      "build_args": "",
      "capi": True,
      "coverage": False,
      "wpt_args": "",
      "number_of_wpt_chunks": 20,
  },
  ```

- **Change B:** Add two tests:

  ```python
  def test_linux_pr(self) -> None:
      matrix = json.loads(Config("linux-pr").to_json())["matrix"]
      self.assertEqual(len(matrix), 1)
      job = matrix[0]
      self.assertEqual(job["name"], "Linux (Unit Tests, WPT)")
      self.assertEqual(job["workflow"], "linux")
      self.assertTrue(job["wpt"])
      self.assertTrue(job["unit_tests"])
      self.assertEqual(job["number_of_wpt_chunks"], 4)

  def test_full_includes_windows_wpt(self) -> None:
      matrix = json.loads(Config("full").to_json())["matrix"]
      windows = next(job for job in matrix if job["workflow"] == "windows")
      self.assertTrue(windows["wpt"])
      self.assertIn("WPT", windows["name"])
  ```

- **Acceptance:** `test_empty`, `test_full`, `test_linux_pr`, and
  `test_full_includes_windows_wpt` all pass; no other expected dict changes.
- **Gotchas:** `test_empty` compares `Config("")` to a hardcoded dict. Because `Config("")`
  defaults to `full`, it is the test that catches the new Windows `wpt: true`. `test_full`
  compares `full` to `""`, so it stays consistent.

#### P1.4 — Verify the parser locally

- **State:** `NOT_RUN` · **Depends:** P1.3 · **Required:** yes
- **Commands (PowerShell):**
  ```powershell
  $env:PYTHONPATH = "python"
  python -m unittest servo.try_parser -v
  python python/servo/try_parser.py full
  python python/servo/try_parser.py linux-pr
  ```
- **Acceptance:** All tests pass; the JSON outputs match P1.1/P1.2.
- **If `unittest` cannot import `servo`:** use `python -m unittest discover -s python -p
  "try_parser.py"` or `./mach test-python`; record which command was used.
- **Evidence:** `local=python -m unittest servo.try_parser output=OK sha=<sha>`.

---

### Phase 2 — PR and push triggers

#### P2.1 — Run the PR gate

- **State:** `NOT_RUN` · **Depends:** P1.4 · **Required:** yes
- **Goal:** PRs run unit tests, lint, and the Linux WPT smoke sample.
- **File:** `.github/workflows/main.yml`
- **Anchor:** The `python ./python/servo/try_parser.py ...` line in the `decision` job
  (currently line 39).
- **Change:**

  ```yaml
  python ./python/servo/try_parser.py ${{ github.event_name == 'pull_request' && 'linux-pr lint' || github.event_name == 'push' && 'full macos-arm-capi bencher production-bencher coverage' || 'fail-fast full' }}
  ```

- **Acceptance:** A PR run's `decision` output matrix is exactly two entries:
  - `Linux (Unit Tests, WPT)` with `wpt: true`, `number_of_wpt_chunks: 4`
  - `Lint`
- **Verify:** After pushing and opening a PR:
  ```powershell
  gh pr checks <pr-number> --watch
  gh run view <run-id> --json jobs
  ```
  Confirm the Linux job has a `Linux WPT` child job and the run uploads
  `wpt-full-logs-linux` and `wpt-live-report-linux`.
- **Rollback:** Restore `'linux-unit-tests lint'`.
- **Gotchas:** Do **not** add `linux-unit-tests` back alongside `linux-pr`; it would merge
  and set `number_of_wpt_chunks` to 20. `linux-pr` already includes unit tests.
- **Cost:** 4 chunks, not 20. If CI cost is still too high, reduce to 2 chunks in a
  follow-up; do not remove WPT from PRs.

#### P2.2 — Verify the main-push path

- **State:** `NOT_RUN` · **Depends:** P1.4 · **Required:** yes
- **Goal:** Confirm `full` on `main` runs both Linux and Windows WPT.
- **Files:** none (verification only; P1.2 is the change).
- **Verify:** After P8.3, inspect the `main` push run:
  ```powershell
  gh run view <main-run-id> --json jobs
  ```
  Required jobs/children:
  - `Linux WPT` (20 chunks)
  - `Windows / WPT` (5 chunks)
  - `WPT Evidence Gate`
- **Acceptance:** Both WPT jobs ran; neither is `skipped`.
- **Gotchas:** `windows.yml`'s `wpt` job is `if: ${{ inputs.wpt }}`. If it is skipped,
  the merge did not set `wpt: true`; inspect the `decision` output JSON from the run.

#### P2.3 — Optional: skip smoke WPT for docs-only PRs

- **State:** `NOT_RUN` · **Depends:** P2.1 · **Required:** no
- **Goal:** Avoid 4 WPT chunks for changes that cannot affect the engine.
- **Options:**
  - Add a job-level `if` using a changed-files filter (new action dependency), or
  - Leave the current behavior (run on all PRs) and revisit if cost is a problem.
- **Recommendation:** Defer. The 4-chunk smoke is cheap enough, and a docs-only skip adds a
  new dependency and a new failure mode. If implemented, prefer a small `paths-ignore`
  allowlist scoped to the WPT job only, not the whole `Main` workflow.

---

### Phase 3 — Windows WPT enablement and parity

#### P3.1 — Make Windows WPT emit `wptreport` JSON

- **State:** `NOT_RUN` · **Depends:** P0.1 · **Required:** yes
- **Goal:** Produce the structured JSON that `wpt_pass_rate.py` consumes.
- **File:** `.github/workflows/windows-wpt.yml`
- **Anchor:** The `./mach test-wpt` command in the `windows-wpt` job.
- **Change:** Add one flag after `--log-raw`:

  ```yaml
  ./mach test-wpt \
    --profile ${{ inputs.profile }} --processes 4 --timeout-multiplier 8 \
    --total-chunks ${{ env.max_chunk_id }} --this-chunk ${{ matrix.chunk_id }} \
    --log-raw wpt-full-logs/${{ env.NAME }}/${{ matrix.chunk_id }}.log \
    --log-wptreport wpt-full-logs/${{ env.NAME }}/wptreport/${{ matrix.chunk_id }}.json \
    --log-raw-stable-unexpected wpt-filtered-logs/${{ env.NAME }}/${{ matrix.chunk_id }}.log \
    --filter-intermittents wpt-filtered-logs/${{ env.NAME }}/${{ matrix.chunk_id }}.json \
    ${{ inputs.wpt-args }}
  ```

- **Acceptance:** `wpt-full-logs-windows` contains `windows/wptreport/1.json` …
  `5.json`; each has `run_info.revision` equal to the run SHA.
- **Verify:** After a Windows WPT run, download the artifact and inspect:
  ```powershell
  python -c "import json,glob; [print(p, json.load(open(p,encoding='utf-8'))['run_info']['revision'], len(json.load(open(p,encoding='utf-8'))['results'])) for p in glob.glob('windows/wptreport/*.json')]"
  ```
- **Rollback:** Remove the `--log-wptreport` line.
- **Gotchas:** The `wptreport` directory is created by the logger (as on Linux); do not add
  a `mkdir` unless the run proves otherwise. If the logger does not create it, add
  `mkdir -p wpt-full-logs/${{ env.NAME }}/wptreport` before the command.

#### P3.2 — Windows report parity and live pass rate

- **State:** `NOT_RUN` · **Depends:** P3.1 · **Required:** yes
- **Goal:** Windows WPT reports unexpected results and publishes a live pass rate, matching
  Linux. This ticket implements the Windows half of P4.2 in the same commit; P4.2 is the
  tracker alias for the pass-rate artifact, not a separate code change.
- **File:** `.github/workflows/windows-wpt.yml`, job `report-test-results`
- **Change A:** After the existing "Merge logs (full)" step, add:

  ```yaml
  - name: Download full logs
    if: ${{ !cancelled() }}
    uses: actions/download-artifact@v8
    with:
      name: wpt-full-logs-${{ env.NAME }}
      path: full-results

  - name: Compute live pass rate
    if: ${{ !cancelled() }}
    run: |
      python etc/ci/wpt_pass_rate.py \
        --reports-dir full-results/${{ env.NAME }}/wptreport \
        --expected-revision ${{ github.sha }} \
        --run-id ${{ github.run_id }} \
        --output-markdown wpt-live-${{ env.NAME }}.md \
        --output-json wpt-live-${{ env.NAME }}.json
      cat wpt-live-${{ env.NAME }}.md >> "$GITHUB_STEP_SUMMARY"

  - name: Upload live pass-rate report
    if: ${{ !cancelled() }}
    uses: actions/upload-artifact@v7
    with:
      name: wpt-live-report-${{ env.NAME }}
      path: |
        wpt-live-${{ env.NAME }}.md
        wpt-live-${{ env.NAME }}.json
  ```

- **Change B:** After the existing "Upload aggregated results" step, add:

  ```yaml
  - name: Report results
    if: ${{ !cancelled() }}
    run: |
      etc/ci/report_aggregated_expected_results.py \
        --tag="${{ env.NAME }}-wpt" \
        results/${{ env.NAME }}/*.json
    env:
      GITHUB_CONTEXT: ${{ toJson(github) }}
      GITHUB_TOKEN: ${{ secrets.GITHUB_TOKEN }}
      RESULTS: ${{ toJson(needs.*.result) }}
  ```

- **Acceptance:** A Windows WPT run produces:
  - `wpt-live-report-windows` (`wpt-live-windows.md/.json`)
  - a `Process WPT Results` job that does not fail on a clean run
  - `wpt-live-windows.md` shows both the harness `OK` rate and the assertion pass rate
- **Verify:** `gh run view <run-id> --json jobs`; download the artifact; inspect the
  markdown.
- **Rollback:** Remove the added steps.
- **Gotchas:** The `report-test-results` job is in a reusable workflow; `needs.*.result`
  refers to `windows-wpt`. If the check-run POST fails due to fork permissions, the script
  logs it but does not fail the step (it uses `curl ... .wait()` without checking the exit
  code). Do not add `continue-on-error` to the WPT test job.

#### P3.3 — Report jobs must not require elevated token scopes

- **State:** `NOT_RUN` · **Depends:** P3.2 · **Required:** yes
- **Goal:** Keep the report jobs runnable under the repository's read-only default
  `GITHUB_TOKEN`, and keep the artifacts as the durable evidence.
- **Files:** `.github/workflows/linux-wpt.yml`, `.github/workflows/windows-wpt.yml`
- **Why not workflow-level `permissions`:** these workflows are called through
  `main.yml`/`try.yml` → `dispatch-workflow.yml` → `linux.yml`/`windows.yml`. GitHub
  allows a called workflow to *reduce* but not *elevate* permissions. This repository's
  default token is read-only, so declaring `checks: write` / `pull-requests: write` in the
  callee caused a `Main` startup failure (run `48008257465`, annotation: "requesting
  'actions: read, checks: write, pull-requests: write', but is only allowed 'actions: none,
  checks: none, pull-requests: none'"). Granting them would require editing every top-level
  caller; that blast radius is not justified by an optional check-run.
- **Change:** no `permissions:` block in the WPT workflows. `report_aggregated_expected_results.py`
  keeps writing the job summary and uploading artifacts; its check-run/comment publication
  is best-effort (a 403 under the default token is non-fatal because the request is
  fire-and-forget).
- **Acceptance:** `Process WPT Results` completes and uploads `stable-unexpected-results-*`
  and `wpt-live-report-*`; no startup failure. The aggregated check run may be absent.
- **Gotcha:** Do not "fix" a missing check run by adding `checks: write` to the callee. If a
  check run is required, add a reporting job to the *top-level* workflow with explicit
  permissions and download the artifacts there.

#### P3.4 — Optional: configurable Windows chunk count

- **State:** `NOT_RUN` · **Depends:** P3.2 · **Required:** no
- **Goal:** Allow `number-of-wpt-chunks` to control the Windows matrix instead of the
  hardcoded 5.
- **Files:** `.github/workflows/windows-wpt.yml`, `.github/workflows/windows.yml`,
  `.github/workflows/dispatch-workflow.yml`
- **Change sketch:**
  - `windows-wpt.yml`: add `number-of-wpt-chunks` input (default 5), replace the static
    matrix with `fromJSON` over a generated list, and use the input for `--total-chunks`.
  - `windows.yml`: add `number-of-wpt-chunks` input (default 5) and pass it to
    `windows-wpt.yml`.
  - `dispatch-workflow.yml`: pass `number-of-wpt-chunks` in the `win` block.
- **Recommendation:** Defer until Windows WPT is stable at 5 chunks. Changing matrix
  generation is easy to get wrong and is not required to close the audit gap.

---

### Phase 4 — Live pass-rate publication

#### P4.1 — Linux live pass-rate artifact

- **State:** `NOT_RUN` · **Depends:** P0.1 · **Required:** yes
- **Goal:** Publish an honest per-run Linux pass rate from the `wptreport` JSON.
- **File:** `.github/workflows/linux-wpt.yml`, job `report-test-results`
- **Change:** After the "Merge logs (full)" step, add:

  ```yaml
  - name: Download full logs
    if: ${{ !cancelled() && !inputs.wpt-sync-from-upstream }}
    uses: actions/download-artifact@v8
    with:
      name: wpt-full-logs-linux
      path: full-results

  - name: Compute live pass rate
    if: ${{ !cancelled() && !inputs.wpt-sync-from-upstream }}
    run: |
      python etc/ci/wpt_pass_rate.py \
        --reports-dir full-results/linux/wptreport \
        --expected-revision ${{ github.sha }} \
        --run-id ${{ github.run_id }} \
        --output-markdown wpt-live-linux.md \
        --output-json wpt-live-linux.json
      cat wpt-live-linux.md >> "$GITHUB_STEP_SUMMARY"

  - name: Upload live pass-rate report
    if: ${{ !cancelled() && !inputs.wpt-sync-from-upstream }}
    uses: actions/upload-artifact@v7
    with:
      name: wpt-live-report-linux
      path: |
        wpt-live-linux.md
        wpt-live-linux.json
  ```

- **Acceptance:** `wpt-live-report-linux` exists; the markdown reports:
  - revision = run SHA
  - assertion pass rate (headline)
  - harness `OK` rate (separate)
  - `SKIP`/`NOTRUN` not counted as passes
- **Verify:** Download the artifact and check `revision` and the two rates. Confirm
  `wpt_pass_rate.py` would fail on a mixed-revision report (unit test or synthetic JSON).
- **Rollback:** Remove the three steps.
- **Gotchas:** Do not place this before the full-log merge; the merged artifact is the
  input. Do not publish on `wpt-sync-from-upstream` runs (they use `--always-succeed`).

#### P4.2 — Windows live pass-rate artifact

- **State:** `NOT_RUN` · **Depends:** P3.1 · **Required:** yes
- **Goal:** Same as P4.1 for Windows.
- **File:** `.github/workflows/windows-wpt.yml` (implemented together with P3.2; do not
  make a second, separate edit).
- **Acceptance:** `wpt-live-report-windows` exists with the same fields.
- **Gotchas:** If Windows WPT is skipped, this artifact does not exist; the evidence gate
  must fail for `main`/`merge_group` runs.

#### P4.3 — Optional: persistent dashboard / committed report

- **State:** `NOT_RUN` · **Depends:** P4.1, P4.2 · **Required:** no
- **Options:**
  - A scheduled job that downloads the latest artifacts and commits
    `docs/embedding/WPT_LIVE_PASS_RATE.md` on a `wpt-live` branch.
  - A small static dashboard generated from the JSON artifacts.
- **Recommendation:** Defer. Artifacts plus the job summary are enough for the audit; a
  committed report introduces a bot commit and merge noise. If implemented, make it
  read-only and never gate on it.

---

### Phase 5 — WPT evidence / freshness gate

#### P5.1 — Add `etc/ci/check_wpt_evidence.py`

- **State:** `NOT_RUN` · **Depends:** P0.1 · **Required:** yes
- **Goal:** A deterministic gate that fails a run when required WPT artifacts are absent.
- **File to create:** `etc/ci/check_wpt_evidence.py`
- **Implementation:** Use Appendix C.1 verbatim (standard library only; no new deps).
- **Behavior:**
  - `--event pull_request`: require `wpt-full-logs-linux`, `wpt-live-report-linux`.
  - `--event push|merge_group|workflow_dispatch`: require the Linux set **and**
    `wpt-full-logs-windows`, `wpt-live-report-windows`.
  - `--dry-run-json <file>`: read an artifacts payload from disk for tests/offline checks.
  - Paginate artifact listings; skip expired artifacts.
  - Exit 0 only when every required artifact is present.
- **Unit test (optional but recommended):** `etc/ci/tests/test_check_wpt_evidence.py`
  - missing Windows on a `push` payload → exit 1
  - complete `pull_request` payload → exit 0
  - expired artifact is not counted
- **Verify:**
  ```powershell
  python etc/ci/check_wpt_evidence.py --help
  python -m unittest discover -s etc/ci/tests -p "test_check_wpt_evidence.py" -v
  ```
- **Gotchas:** The artifact names must match §4.2 exactly. If a later ticket renames an
  artifact, update the checker and its test in the same commit.

#### P5.2 — Add the `wpt-evidence` job to `main.yml`

- **State:** `NOT_RUN` · **Depends:** P4.1, P4.2, P5.1 · **Required:** yes
- **Goal:** Make the run itself fail when the expected WPT evidence is missing.
- **File:** `.github/workflows/main.yml`
- **Change:** Add a job after `build` (before or after `build-result`):

  ```yaml
  wpt-evidence:
    name: WPT Evidence Gate
    runs-on: ubuntu-latest
    needs: ["build"]
    if: always()
    permissions:
      actions: read
      contents: read
    steps:
      - uses: actions/checkout@v6
        with:
          sparse-checkout: |
            etc/ci/check_wpt_evidence.py
          sparse-checkout-cone-mode: false
      - name: Check required WPT artifacts
        env:
          GH_TOKEN: ${{ secrets.GITHUB_TOKEN }}
        run: |
          python3 etc/ci/check_wpt_evidence.py \
            --repo "${{ github.repository }}" \
            --run-id "${{ github.run_id }}" \
            --event "${{ github.event_name }}"
  ```

- **Acceptance:**
  - PR run with Linux smoke artifacts → gate passes.
  - `main`/`merge_group` run with Linux + Windows artifacts → gate passes.
  - A run missing `wpt-full-logs-windows` → gate fails with a clear `MISSING` list.
- **Negative test (do not merge):** Create a scratch branch where `full` does **not** add
  `windows-wpt`, dispatch `Main`, confirm the gate fails, then delete the branch.
- **Gotchas:** `needs: build` waits for the whole matrix, including WPT jobs. If the WPT
  job is skipped, its artifacts are absent and the gate fails — which is the intended
  behavior. Do not add `continue-on-error`.
- **Ordering:** This job must land **after** P4.1/P4.2; otherwise PR/main runs will fail
  because `wpt-live-report-*` does not exist yet.

#### P5.3 — Optional: scheduled freshness check

- **State:** `NOT_RUN` · **Depends:** P5.2 · **Required:** no
- **Goal:** Catch "latest `main` has no recent WPT" even if no `Main` run happened.
- **New file:** `.github/workflows/wpt-freshness.yml`
- **Design:**
  - `schedule: cron: "0 6 * * *"` and `workflow_dispatch`.
  - Query the latest `main` commit and the most recent successful WPT artifacts/runs.
  - Fail (or open an issue) if the latest `main` SHA has no WPT evidence within 7 days.
- **Recommendation:** Implement only if the in-run gate proves insufficient. The in-run
  gate already blocks a main push without evidence; a scheduled check is a backstop.

#### P5.4 — Enable the `main` ruleset so the gate is actually enforced

- **State:** `NOT_RUN` · **Depends:** P5.2 · **Required:** yes
- **Goal:** Make `WPT Evidence Gate` a *required* status check. Without this, the gate is a
  red X on a run that nobody is blocked by, and a direct push to `main` can bypass it.
- **Verified starting state (2026-12-08):**
  - `gh api repos/peter14l/servo/branches/main/protection` → `404 Branch not protected`
  - `gh api repos/peter14l/servo/rulesets` → `[]`
  - authenticated user has `admin: true` on the repo
- **Change:** create a repository ruleset targeting `refs/heads/main`:
  - require a pull request before merging (0 approving reviews is acceptable for a
    single-maintainer repo — the point is the PR *run*, not a second human);
  - require the status check `WPT Evidence Gate`;
  - block force pushes and deletions.
- **Commands (PowerShell):**
  ```powershell
  $body = @{
    name = "main-wpt-gate"
    target = "branch"
    enforcement = "active"
    conditions = @{ ref_name = @{ include = @("refs/heads/main"); exclude = @() } }
    rules = @(
      @{ type = "pull_request";
         parameters = @{ required_approving_review_count = 0
                         dismiss_stale_reviews_on_push = $false
                         require_code_owner_review = $false
                         require_last_push_approval = $false
                         required_review_thread_resolution = $false } },
      @{ type = "required_status_checks";
         parameters = @{ strict_required_status_checks_policy = $false
                         required_status_checks = @(@{ context = "WPT Evidence Gate" }) } },
      @{ type = "non_fast_forward" },
      @{ type = "deletion" }
    )
  } | ConvertTo-Json -Depth 8
  gh api -X POST repos/peter14l/servo/rulesets --input - <<< $body
  ```
  If the shell cannot pipe heredocs, write `$body` to a temp file and use
  `gh api -X POST repos/peter14l/servo/rulesets --input <file>`.
- **Acceptance:**
  - `gh api repos/peter14l/servo/rulesets` lists `main-wpt-gate` with `enforcement: active`.
  - A push directly to `main` is rejected.
  - A PR whose `WPT Evidence Gate` is failing, skipped, or missing cannot be merged.
- **Gotchas:**
  - The `context` must match the job's `name:` exactly (`WPT Evidence Gate`). A renamed job
    silently stops being required. If P5.2 changes the name, change the ruleset in the same
    commit.
  - Requiring the *gate* rather than the individual WPT jobs is deliberate: job names carry
    matrix suffixes and change with the matrix. The gate is a single stable context.
  - This is a repo-settings change, not a file. Record it in the tracker with the date and
    the ruleset ID; it cannot be reviewed in a diff and cannot be reverted by `git revert`.
  - On a public repo, rulesets apply to forks' PRs as well; the gate must therefore pass on
    fork PRs too. If fork permissions block the check, the PR cannot merge — decide
    explicitly whether that is acceptable before enabling.
- **Rollback:** `gh api -X DELETE repos/peter14l/servo/rulesets/<id>`. Do this only with a
  recorded reason; disabling the ruleset re-opens direct pushes to `main`.

---

### Phase 6 — Inclusion-filter diagnostic

#### P6.1 — Add `etc/ci/wpt_scope_report.py`

- **State:** `NOT_RUN` · **Depends:** P0.1 · **Required:** yes
- **Goal:** Measure and explain the ~3,003-declared / ~104-executed gap without changing
  test scope.
- **File to create:** `etc/ci/wpt_scope_report.py`
- **Implementation:** Use Appendix C.2 as the baseline. It must:
  - Parse merged raw logs (`*.log`) as JSON lines.
  - Per chunk, count:
    - `suite_start` declared tests
    - `test_start`
    - `test_end`
    - terminal statuses (`OK`, `SKIP`, `FAIL`, `TIMEOUT`, `ERROR`, `CRASH`, `NOTRUN`)
  - Parse `tests/wpt/include.ini` into a tree using indentation and inheritance
    (root `skip: true`; `skip` inherited from the nearest ancestor).
  - For each declared test URL, compute whether `include.ini` includes it.
  - Aggregate by top-level suite and by chunk.
  - Emit markdown + JSON.
- **Acceptance:** The report answers:
  1. How many declared tests are excluded by `include.ini`?
  2. How many declared-and-included tests actually started?
  3. How many started tests produced a terminal result?
  4. Which top-level suites dominate the declared/executed gap?
- **Verify:**
  ```powershell
  python etc/ci/wpt_scope_report.py --help
  python etc/ci/wpt_scope_report.py `
    --logs-dir <downloaded>/linux/raw `
    --include-ini tests/wpt/include.ini `
    --meta-dir tests/wpt/meta `
    --output-markdown wpt-scope-linux.md `
    --output-json wpt-scope-linux.json
  ```
- **Gotchas:**
  - Do not import `wptrunner` in the report job; it may not have the WPT Python deps.
    The local parser in Appendix C.2 mirrors `manifestinclude.py`'s inheritance rule.
  - `include.ini` section names are relative to their parent; the tree path is built from
    the indentation stack. Do not treat `[css-box]` as a top-level `css-box`.
  - `[css-masking]` has no `skip`; it inherits `[css]`'s `skip: false`. This is why a
    simple "count sections with `skip: false`" is wrong.
  - `suite_start.tests` may be a list of strings or objects; normalize both.
  - Malformed JSON lines (the last run had a split `10.json`) must be ignored, not crash.
- **Test fixture:** Add a tiny log fixture with one chunk: 10 declared, 4 included, 3
  started, 3 ended. Assert the counts and the markdown table.

#### P6.2 — Wire the scope report into Linux WPT

- **State:** `NOT_RUN` · **Depends:** P6.1, P4.1 · **Required:** yes
- **File:** `.github/workflows/linux-wpt.yml`, job `report-test-results`
- **Change:** After the full-log download used by P4.1, add:

  ```yaml
  - name: Compute WPT scope report
    if: ${{ !cancelled() && !inputs.wpt-sync-from-upstream }}
    run: |
      python etc/ci/wpt_scope_report.py \
        --logs-dir full-results/linux/raw \
        --include-ini tests/wpt/include.ini \
        --meta-dir tests/wpt/meta \
        --output-markdown wpt-scope-linux.md \
        --output-json wpt-scope-linux.json
      cat wpt-scope-linux.md >> "$GITHUB_STEP_SUMMARY"

  - name: Upload WPT scope report
    if: ${{ !cancelled() && !inputs.wpt-sync-from-upstream }}
    uses: actions/upload-artifact@v7
    with:
      name: wpt-scope-report-linux
      path: |
        wpt-scope-linux.md
        wpt-scope-linux.json
  ```

- **Acceptance:** `wpt-scope-report-linux` exists on every non-sync Linux WPT run.
- **Gotchas:** The raw logs are under `full-results/linux/raw` (the merged artifact
  preserves `linux/raw/*.log`). Confirm the path on the first run; if the artifact layout
  differs, adjust the `--logs-dir` and record the actual path in the operator guide.

#### P6.3 — Write `docs/embedding/WPT_COVERAGE_SCOPE.md`

- **State:** `NOT_RUN` · **Depends:** P6.2 · **Required:** yes
- **Goal:** Document what the default WPT run actually covers and why.
- **Content:**
  - The observed numbers from the first scope artifact (declared/included/started/ended).
  - The `include.ini` structure (root skip, enabled top-level dirs, nested overrides).
  - The **honest conclusion**: the default run executes a small subset; `include.ini` is
    **not** the filter in the measured run (it excluded 0 tests). The dominant loss is
    runner queue drops, plus an unexplained declared/executed remainder. 2,080 results or
    "0 unexpected" is not a full-suite pass rate.
  - The **decision**: keep the current scope for CI cost, or expand it incrementally (P6.4).
- **Acceptance:** The doc quantifies the gap and does not blame WPT or the harness without
  evidence.
- **Gotchas:** Do not edit `include.ini` in this ticket. The doc is a report, not a change.

#### P6.4 — Human decision on `include.ini` scope

- **State:** `NOT_RUN` · **Depends:** P6.3 · **Required:** yes (human gate)
- **Decision to make:** Keep the current executed scope as the default CI run, or expand it.
- **Recommendation:** Keep the current scope for PR smoke and main CI; fix the runner queue
  drops before expanding the manifest, because most declared tests never reach a runner.
  Add a separate scheduled/optional "broad" run with a larger `wpt-args`/manifest if broader
  coverage is needed. Expanding the default run multiplies CI time and expectation
  maintenance; it is a product decision, not an AI-default.
- **If "expand":** Open a follow-up plan with a measured per-suite cost/benefit and a
  staged rollout. Do not combine it with this plan.
- **If "keep":** Add a short note to `WPT_COVERAGE_SCOPE.md` and the operator guide.

---

### Phase 7 — Documentation reconciliation

All Phase 7 tickets depend on P8.3 (a real main run with Linux + Windows evidence). Do not
write "latest run" numbers before that run exists.

**Merge-surface warning (verified 2026-12-08).** `wpt-ci-gating` is based on `origin/main`,
but `private-search-isolation` is **63 commits ahead** of `main` and already rewrites two of
these files:

| File | Changes on `private-search-isolation` |
|---|---|
| `PRODUCTION_REPORT.md` | 8 lines (C API version 0.1.0 → 0.3.0) |
| `docs/embedding/BROWSERD_PUBLIC_RELEASE_TRACKER.md` | **197 lines** |

Landing P7.2/P7.4 on `main` first does not create a conflict that can be avoided by
reordering: whatever order the two branches merge in, these files diverge. The conflict is
unavoidable, so it is handled explicitly rather than deferred:

1. Write P7.2/P7.4 as **additive sections** (a new `##` block, no restructuring, no
   reflowing of neighbouring text). Additive edits are the cheapest to resolve.
2. When `private-search-isolation` next merges `main` (or vice versa), resolve by keeping
   **both**: the branch's content changes and the new WPT sections. Never drop the branch's
   C API / release-tracker edits to simplify the merge.
3. Record the resolution in the P8.4 tracker row.

#### P7.1 — Update `docs/embedding/WPT_CONFORMANCE_BASELINE.md`

- **State:** `NOT_RUN` · **Depends:** P6.3, P8.3 · **Required:** yes
- **Change:** Keep the static warning banner. Add a new section:
  `## Live execution status (as of <date>)` containing:
  - latest `main` WPT run ID and SHA
  - Linux and Windows status (executed/skipped)
  - assertion pass rate and harness rate from `wpt-live-report-*`
  - the inclusion-filter caveat and a link to `WPT_COVERAGE_SCOPE.md`
  - a link to `wpt-live-report-*` artifacts
- **Acceptance:** The document no longer implies that the static `146,706 FAIL` count is a
  live pass rate. It points to the live artifacts.

#### P7.2 — Update `PRODUCTION_REPORT.md`

- **State:** `NOT_RUN` · **Depends:** P8.3 · **Required:** yes
- **Change:** Add a short `## WPT & CI status (<date>)` section near the top (after the
  verdict) and update the W1 workstream text. Use Appendix D.2.
- **Acceptance:** The report states: latest push WPT status, last WPT SHA distance, Windows
  WPT status, and the link to the plan. It does not claim conformance.
- **Gotcha:** Add a new section only. Do not touch the C API lines (`v0.1.0` → `v0.3.0`
  edits) or the W5 table — those are owned by `private-search-isolation` and editing them
  here guarantees a merge conflict.

#### P7.3 — Update `docs/embedding/PRODUCTION_READINESS.md`

- **State:** `NOT_RUN` · **Depends:** P8.3 · **Required:** yes
- **Change:** Update the C1 (web conformance) evidence row and any "WPT" mentions:
  - full-suite live pass rate: still `NOT_RUN`/`BLOCKED` unless a full run exists
  - last executed subset: cite the run ID and SHA
  - Windows WPT: cite the new Windows run or `NOT_RUN`
- **Acceptance:** The scorecard does not silently upgrade C1 based on the subset run.

#### P7.4 — Update `docs/embedding/BROWSERD_PUBLIC_RELEASE_TRACKER.md`

- **State:** `NOT_RUN` · **Depends:** P8.3 · **Required:** yes
- **Change:** Add a note under REL-0/REL-1 that WPT evidence is now gated per SHA, and that
  the static expectations baseline is not a pass rate. Link to the plan and the live
  artifacts.
- **Acceptance:** The release tracker does not treat "0 unexpected" as "browser-ready".
- **Gotcha:** This file has 197 lines of unmerged changes. Append a self-contained note near
  the REL-0/REL-1 rows; do not renumber, reformat, or reorder the existing tables.

#### P7.5 — Write `docs/embedding/WPT_CI_GATING.md`

- **State:** `NOT_RUN` · **Depends:** P5.2, P6.2 · **Required:** yes
- **Goal:** Operator guide for the new gates.
- **Content:**
  - Trigger matrix (from §4.1).
  - How to run a targeted WPT on any branch (`WPT` workflow or `Main` dispatch).
  - How to read `wpt-live-report-*` and `wpt-scope-report-linux`.
  - What to do when the evidence gate fails (check the artifact list, not the job name).
  - What not to do (no `--always-succeed`, no expectation edits, no "Windows skipped =
    passed").
  - Cost notes (PR 4 chunks, main Linux 20 + Windows 5).
- **Acceptance:** A new contributor can run and interpret the gates without reading this
  plan.

---

### Phase 8 — Validation and rollout

#### P8.1 — Local verification suite

- **State:** `NOT_RUN` · **Depends:** P2.1, P3.2, P4.1, P5.1, P6.1 · **Required:** yes
- **Commands (PowerShell):**
  ```powershell
  $env:PYTHONPATH = "python"
  python -m unittest servo.try_parser -v
  python python/servo/try_parser.py full | python -m json.tool
  python python/servo/try_parser.py linux-pr | python -m json.tool
  python etc/ci/check_wpt_evidence.py --help
  python etc/ci/wpt_scope_report.py --help
  python etc/ci/wpt_pass_rate.py --meta-dir tests/wpt/meta
  git diff --check
  ```
- **YAML validation:** If `actionlint` is installed, run
  `actionlint .github/workflows/*.yml`. If not, use a Python YAML parse:
  ```powershell
  python -c "import glob,yaml; [yaml.safe_load(open(p,encoding='utf-8')) for p in glob.glob('.github/workflows/*.yml')]; print('YAML OK')"
  ```
- **Acceptance:** Parser tests pass; both JSON outputs match the expected matrix; scripts
  show help; no whitespace errors; YAML parses.
- **Gotchas:** Do not run a local full WPT (the Windows build is not feasible here). Record
  `NOT_RUN` for build/WPT and rely on CI.

#### P8.2 — PR verification

- **State:** `NOT_RUN` · **Depends:** P8.1 · **Required:** yes
- **Commands:**
  ```powershell
  git push -u origin wpt-ci-gating
  gh pr create --base main --head wpt-ci-gating --title "ci(wpt): gate PRs and main on WPT evidence" --body-file <body.md>
  gh pr checks --watch
  ```
- **Acceptance:**
  - The PR run's matrix is `Linux (Unit Tests, WPT)` + `Lint`.
  - The Linux WPT smoke job runs 4 chunks and completes.
  - `wpt-full-logs-linux` and `wpt-live-report-linux` artifacts exist.
  - `WPT Evidence Gate` passes.
- **If it fails:** Mark `FAILED`, capture the run ID and the failing job log. Do not
  disable the gate to merge. Fix the cause in a new commit and re-run.

#### P8.3 — `main` verification

- **State:** `NOT_RUN` · **Depends:** P8.2 · **Required:** yes
- **Precondition:** Human approval (G2). Merge through the merge queue if available;
  otherwise squash-merge after the PR is green.
- **Acceptance (record all):**
  - `main` push run ID and SHA.
  - `Linux WPT` ran 20 chunks; `wpt-full-logs-linux` and `wpt-live-report-linux` exist.
  - `Windows / WPT` ran 5 chunks; `wpt-full-logs-windows` and `wpt-live-report-windows`
    exist.
  - `WPT Evidence Gate` passes.
  - No WPT job is `skipped`.
- **Commands:**
  ```powershell
  gh run list --branch main --limit 5
  gh run view <run-id> --json jobs,headSha,conclusion
  gh run download <run-id> --name wpt-live-report-linux
  gh run download <run-id> --name wpt-live-report-windows
  ```
- **Gotchas:** If the Windows WPT job fails because of infrastructure (runner image,
  timeout), do not mark it `PASSED`. Mark `FAILED` or `BLOCKED` with the job log. A stable
  advisory window is allowed only if the tracker records it explicitly and a follow-up
  ticket exists; the evidence gate still requires the artifact.

#### P8.4 — Validate `private-search-isolation`

- **State:** `NOT_RUN` · **Depends:** P8.3 · **Required:** yes
- **Goal:** Get WPT evidence for the actual 63-commit branch, not just `main`.
- **Option A (recommended):** After merging the CI plan to `main`, merge `main` into
  `private-search-isolation` and open a PR to `main`. The PR runs the 4-chunk smoke; the
  merge queue/main run covers the full set after merge.
- **Option B (targeted):** Dispatch the new `WPT` workflow on the branch:
  ```powershell
  gh workflow run wpt.yml --ref private-search-isolation -f platform=both -f number-of-wpt-chunks=20
  ```
  (Windows still uses its 5-chunk default until P3.4.)
- **Option C (full matrix):**
  ```powershell
  gh workflow run main.yml --ref private-search-isolation
  ```
  This runs `fail-fast full` on the branch; it is slower and may surface unrelated failures.
- **Acceptance:** A WPT run on `private-search-isolation` (or its PR merge) records the
  branch SHA and produces Linux + Windows artifacts. The audit addendum is updated with the
  run ID and the new distance-from-HEAD (zero).
- **Gotchas:** Pushing the branch does not trigger `Main`. You must open a PR or dispatch a
  workflow explicitly.
- **Doc reconciliation (required):** merging `main` into `private-search-isolation` conflicts
  in `PRODUCTION_REPORT.md` and `docs/embedding/BROWSERD_PUBLIC_RELEASE_TRACKER.md` (see the
  Phase 7 merge-surface warning). Resolve by keeping **both** the branch's content and the
  new WPT sections; never discard the branch edits. Record the resolved files in this
  ticket's tracker row.

#### P8.5 — Audit close-out

- **State:** `NOT_RUN` · **Depends:** P8.4 · **Required:** yes
- **Change:**
  - Update `docs/embedding/AUDIT_2026-12-08.md` "Verification matrix" with the new run IDs.
  - Update §6 tracker: every required ticket `PASSED` or `BLOCKED` with evidence.
  - Update the top-level verdict only if the evidence changes it. A green Windows build and
    a subset WPT pass do **not** change "not Blink/WebKit/CEF-class".
- **Acceptance:** No required ticket remains `NOT_RUN`. Every `PASSED` has a run ID and SHA.
  Every `BLOCKED` names the decision-maker and the missing input.

---

### Phase 9 — Optional hardening

These are not required to close the audit gap. Do them only after P8.5.

#### P9.1 — Add a targeted `WPT` workflow (recommended)

- **State:** `NOT_RUN` · **Depends:** P8.1 · **Required:** no (recommended)
- **Goal:** Run WPT on any branch without the full `Main` matrix.
- **File to create:** `.github/workflows/wpt.yml`
- **Change:** Use Appendix B.4.
- **Acceptance:** `gh workflow run wpt.yml --ref <branch> -f platform=both` builds and runs
  Linux + Windows WPT only; artifacts are published.
- **Why:** This is the clean answer to "the latest push had no WPT". It makes branch
  validation a one-command operation.

#### P9.2 — Add macOS WPT to `full`

- **State:** `NOT_RUN` · **Depends:** P8.3 · **Required:** no
- **Change:** Add `macos-arm-wpt` to the `full` expansion and ensure `mac-arm64.yml` has a
  WPT job that is actually wired. Verify the build artifact name and chunk defaults.
- **Recommendation:** Do after Linux and Windows are stable for at least one release cycle.

#### P9.3 — Nightly / every-push WPT

- **State:** `NOT_RUN` · **Depends:** P8.3 · **Required:** no
- **Options:**
  - Nightly full WPT on `main` (even if no push) to detect drift.
  - WPT on pushes to long-lived branches (not every feature branch).
- **Recommendation:** Nightly is more useful than every-push; use the `WPT` workflow with a
  schedule and publish the artifact. Do not gate merges on a nightly run.

#### P9.4 — Persistent pass-rate dashboard

- **State:** `NOT_RUN` · **Depends:** P4.3 · **Required:** no
- **Options:** GitHub Pages from artifact JSON; a small static page; a comment on `main`.
- **Recommendation:** Defer until the artifact format stabilizes.

---

## 8. Verification matrix

Fill the **Result** column with `PASSED`, `FAILED`, `BLOCKED`, or `NOT_RUN` and the evidence.

| # | Claim | Verification | Expected | Result |
|---|---|---|---|---|
| V1 | Parser recognizes `linux-pr` as one 4-chunk WPT + unit-test job | `python python/servo/try_parser.py linux-pr` | one job, `wpt=true`, `unit_tests=true`, chunks=4 | `PASSED` — `local=try_parser.py linux-pr` → 1 job `Linux (Unit Tests, WPT)`, `wpt=true`, `unit_tests=true`, `number_of_wpt_chunks=4` |
| V2 | `full` includes Windows WPT | `python python/servo/try_parser.py full` | Windows job `wpt=true`, 6 jobs total | `PASSED` — `local=try_parser.py full` → 6 jobs; `Windows (Unit Tests, Build libservo, WPT, C API)` has `wpt=true` |
| V3 | Parser unit tests pass | `PYTHONPATH=python python -m unittest servo.try_parser -v` | all pass | `PASSED` — 11 tests OK |
| V4 | PR run uses the smoke config | `gh run view <pr-run-id> --json jobs` | `Linux (Unit Tests, WPT)` + `Lint` | `PASSED` — run `48040802934` jobs include `Linux (Unit Tests, WPT)` and `Lint` |
| V5 | PR run produces Linux WPT evidence | `gh run download <pr-run-id> --name wpt-live-report-linux` | artifact exists | `PASSED` — run `48040802934` artifacts `wpt-full-logs-linux`, `wpt-live-report-linux`, `wpt-scope-report-linux` (none expired) |
| V6 | Main run executes Windows WPT | `gh run view <main-run-id> --json jobs` | `Windows / WPT` present, not skipped | `PASSED` — run `48605177760` attempt 2 has `WPT (1)`–`WPT (5)` all executed (1 and 2 failed their tests, 3/4/5 passed); none skipped |
| V7 | Main run produces Windows live pass rate | download `wpt-live-report-windows` | artifact exists, revision = SHA | `PASSED` — `wpt-live-report-windows` from run `48605177760`, revision `1385acbd8e73`, 88.59% (3,386/3,822) over 7 report objects |
| V8 | Evidence gate passes on complete artifacts | `python etc/ci/check_wpt_evidence.py --dry-run-json <complete>.json --event push` | exit 0 | `PASSED` — `local` complete push payload → exit 0, "All required WPT evidence artifacts are present" |
| V9 | Evidence gate fails on missing Windows | `... --dry-run-json <linux-only>.json --event push` | exit 1 with `MISSING` | `PASSED` — `local` Linux-only push payload → exit 1, `MISSING ... wpt-full-logs-windows`, `wpt-live-report-windows` |
| V10 | Live pass rate rejects revision mismatch | `python etc/ci/wpt_pass_rate.py --reports-dir <mixed>` | `ValueError: Revision mismatch` | `PASSED` — `local=unittest discover -s etc/ci/tests` 13/13; `test_mixed_revisions_are_refused` + `test_expected_revision_mismatch_is_refused` OK |
| V11 | Scope report explains declared vs executed | download `wpt-scope-report-linux` | declared/included/started/ended table | `PASSED` — run `48040802934` artifact `wpt-scope-report-linux` (60,054 / 0 / 2,079 / 2,079; 31,702 queued) |
| V12 | Branch `private-search-isolation` has WPT evidence | PR or `WPT` dispatch on the branch | run ID + SHA recorded | `NOT_RUN` — P8.4 is blocked on P8.3/G2 |
| V13 | Docs separate static expectations from live results | read the three updated docs | static warning + live section | `PASSED` (doc-only) — live sections added to `WPT_CONFORMANCE_BASELINE.md`, `PRODUCTION_REPORT.md`, `PRODUCTION_READINESS.md`; `main` fields explicitly `NOT_RUN` |
| V14 | No WPT job is skipped on a qualifying run | `gh run view ... --json jobs` | no `skipped` WPT job | `PASSED` (PR) — run `48040802934` has 4/4 WPT chunk jobs success; `main` full run still `BLOCKED` on G2 |

---

## 9. Risk register

| ID | Risk | Likelihood | Impact | Mitigation | Owner |
|---|---|---|---|---|---|
| R1 | PR smoke raises CI cost/latency | Medium | Medium | 4 chunks; reuse the Linux build; revisit after 2 weeks | CI owner |
| R2 | Windows WPT is flaky or slow (timeout multiplier 8) | High | High | Start on `main` with `fail-fast: false`; keep 5 chunks; capture logs; do not add `continue-on-error`; fix flakes in WPT, not by masking | Windows/CI owner |
| R3 | Evidence gate false negative due to artifact naming/merge | Medium | High | Unit-test the checker with real artifact names; dry-run on a real run; log the full artifact list | CI owner |
| R4 | `wpt_pass_rate.py` revision mismatch on PR merge commits | Medium | Medium | Use `github.sha`; if mismatch occurs, inspect `run_info.revision` and fix the build hash, do not drop the check | CI owner |
| R5 | Fork lacks `checks: write` / `pull-requests: write` | Medium | Low | Explicit `permissions`; artifacts are the durable evidence; reporting failure is visible but not the gate | Repo admin |
| R6 | Expanding `include.ini` explodes CI time | Low (this plan does not expand it) | High | P6 measures first; P6.4 is a human decision; staged rollout | Product/CI |
| R7 | `graphify-out/` dirty state contaminates the PR | High | Low | Selective staging; never `git add -A`; run `graphify update .` after code changes | Executor |
| R8 | `Main` dispatch on a branch runs unrelated failing jobs | Medium | Medium | Use P9.1 targeted `WPT` workflow; otherwise expect unrelated failures and do not mark them as WPT failures | Executor |
| R9 | Static baseline regeneration changes counts and confuses docs | High | Low | Record the new counts; keep the static warning; do not compare them to live pass rates | Docs owner |
| R10 | A skipped Windows WPT is mistaken for a pass | Medium | High | Evidence gate requires the Windows artifact on main/merge_group; tracker treats skipped as `NOT_RUN` | Reviewer |

---

## 10. Rollout and human gates

### 10.1 Branch strategy

```
origin/main
  └─ wpt-ci-gating            (this plan; CI/docs/tests only)
       ├─ commit P0–P2        parser + PR trigger
       ├─ commit P3–P5        Windows + live pass rate + gate
       ├─ commit P6–P7        scope report + docs
       └─ PR to main
            └─ merge queue / squash merge
                 └─ main push: full WPT (Linux 20 + Windows 5)

private-search-isolation       (existing 63-commit work; do not rebase/reorder)
  └─ after the CI plan lands: merge origin/main into it
       └─ open PR to main (smoke WPT) or dispatch wpt.yml (targeted)
```

### 10.2 Human gates

| Gate | When | Human decision | Do not proceed until |
|---|---|---|---|
| G0 | Before P0.1 | Approve this plan and its non-goals | Explicit approval |
| G1 | After P1.4 | Approve the parser/matrix behavior | Local tests pass; diff reviewed |
| G2 | After P8.2 | Approve merging the CI PR to `main` | PR smoke + evidence gate green |
| G3 | After P8.3 | Accept the main-run evidence (including Windows) | Both WPT jobs ran; artifacts exist |
| G4 | After P8.4 | Accept the branch validation and audit close-out | `private-search-isolation` has WPT evidence |

### 10.3 Rollout sequence (exact)

1. Implement P0–P2. Run P1.4. Open a draft PR. Verify the PR smoke (P8.2).
2. Implement P3–P5. The PR smoke still runs; the evidence gate now requires the live
   report. Re-run.
3. Implement P6–P7. Re-run the PR smoke.
4. Human G2: merge to `main`.
5. Observe the `main` push: Linux 20 + Windows 5 + evidence gate (P8.3).
6. Human G3: accept the evidence. Merge `main` into `private-search-isolation`; open a PR
   or dispatch `wpt.yml` (P8.4).
7. Human G4: update the audit addendum and close the tracker (P8.5).

### 10.4 Rollback plan

- **Parser change breaks PR:** revert the `main.yml` PR string to `linux-unit-tests lint`
  first; this restores the old behavior without reverting the parser tests.
- **Windows WPT is too unstable:** keep the job but move it to `workflow_dispatch` only
  (set `windows-wpt` out of `full`) and record a follow-up; do not mark Windows as covered.
  The evidence gate must be relaxed only with an explicit, dated decision.
- **Evidence gate false positives:** revert the `wpt-evidence` job; keep the live-pass-rate
  artifacts. Do not delete the checker; fix the artifact contract.
- **Live pass-rate script fails on a real run:** keep the artifacts (logs) and mark the
  report step `FAILED`; investigate the revision/JSON shape. Do not silently delete the
  step.

---

## 11. Definition of done

A required ticket is done only when all of the following hold:

- [ ] The code/YAML change is committed on `wpt-ci-gating` (or the documented branch).
- [ ] Local verification (P8.1) is recorded with the exact command and result.
- [ ] CI evidence exists for the relevant trigger (PR or main) with a run ID and SHA.
- [ ] The artifact contract in §4.2 is satisfied.
- [ ] The tracker row is `PASSED` with evidence, or `BLOCKED` with a named decision-maker.
- [ ] No `tests/wpt/meta/**` or `tests/wpt/include.ini` change was made to green a gate.
- [ ] No `--always-succeed` or `continue-on-error` was added to a verification path.
- [ ] Docs no longer imply that a subset run or static expectation count is a full pass rate.

The plan is complete when:

- [ ] S1–S8 in §1.2 each have evidence.
- [ ] P8.5 is `PASSED`.
- [ ] The audit addendum cites the new run IDs and states the remaining gaps.
- [ ] The final verdict still says Servo is **not** Blink/WebKit/CEF-class, unless a
      separately approved full-suite conformance effort proves otherwise.

---

## 12. Appendices

### A. Exact command reference

#### A.1 Local parser verification

```powershell
$env:PYTHONPATH = "python"
python -m unittest servo.try_parser -v
python python/servo/try_parser.py full | python -m json.tool
python python/servo/try_parser.py linux-pr | python -m json.tool
```

#### A.2 Local script checks

```powershell
python etc/ci/check_wpt_evidence.py --help
python etc/ci/wpt_scope_report.py --help
python etc/ci/wpt_pass_rate.py --meta-dir tests/wpt/meta
python -c "import glob,yaml; [yaml.safe_load(open(p,encoding='utf-8')) for p in glob.glob('.github/workflows/*.yml')]; print('YAML OK')"
git diff --check
```

#### A.3 GitHub inspection

```powershell
gh run list --branch main --limit 10
gh run view <run-id> --json jobs,headSha,conclusion,createdAt
gh run download <run-id> --name wpt-live-report-linux
gh run download <run-id> --name wpt-live-report-windows
gh run download <run-id> --name wpt-scope-report-linux
```

#### A.4 Targeted WPT on a branch (P9.1)

```powershell
gh workflow run wpt.yml --ref private-search-isolation -f platform=both -f number-of-wpt-chunks=20
```

#### A.5 Full Main dispatch on a branch (heavier)

```powershell
gh workflow run main.yml --ref private-search-isolation
```

### B. Full workflow snippets

#### B.1 `main.yml` decision line (P2.1)

```yaml
python ./python/servo/try_parser.py ${{ github.event_name == 'pull_request' && 'linux-pr lint' || github.event_name == 'push' && 'full macos-arm-capi bencher production-bencher coverage' || 'fail-fast full' }}
```

#### B.2 `linux-wpt.yml` report additions (P4.1 + P6.2)

```yaml
      - name: Download full logs
        if: ${{ !cancelled() && !inputs.wpt-sync-from-upstream }}
        uses: actions/download-artifact@v8
        with:
          name: wpt-full-logs-linux
          path: full-results
      - name: Compute live pass rate
        if: ${{ !cancelled() && !inputs.wpt-sync-from-upstream }}
        run: |
          python etc/ci/wpt_pass_rate.py \
            --reports-dir full-results/linux/wptreport \
            --expected-revision ${{ github.sha }} \
            --run-id ${{ github.run_id }} \
            --output-markdown wpt-live-linux.md \
            --output-json wpt-live-linux.json
          cat wpt-live-linux.md >> "$GITHUB_STEP_SUMMARY"
      - name: Upload live pass-rate report
        if: ${{ !cancelled() && !inputs.wpt-sync-from-upstream }}
        uses: actions/upload-artifact@v7
        with:
          name: wpt-live-report-linux
          path: |
            wpt-live-linux.md
            wpt-live-linux.json
      - name: Compute WPT scope report
        if: ${{ !cancelled() && !inputs.wpt-sync-from-upstream }}
        run: |
          python etc/ci/wpt_scope_report.py \
            --logs-dir full-results/linux/raw \
            --include-ini tests/wpt/include.ini \
            --meta-dir tests/wpt/meta \
            --output-markdown wpt-scope-linux.md \
            --output-json wpt-scope-linux.json
          cat wpt-scope-linux.md >> "$GITHUB_STEP_SUMMARY"
      - name: Upload WPT scope report
        if: ${{ !cancelled() && !inputs.wpt-sync-from-upstream }}
        uses: actions/upload-artifact@v7
        with:
          name: wpt-scope-report-linux
          path: |
            wpt-scope-linux.md
            wpt-scope-linux.json
```

#### B.3 `windows-wpt.yml` run + report additions (P3.1 + P3.2)

```yaml
      - name: Run tests
        shell: bash
        run: |
          mkdir -p wpt-filtered-logs/${{ env.NAME }}
          mkdir -p wpt-full-logs/${{ env.NAME }}
          ./mach test-wpt \
            --profile ${{ inputs.profile }} --processes 4 --timeout-multiplier 8 \
            --total-chunks ${{ env.max_chunk_id }} --this-chunk ${{ matrix.chunk_id }} \
            --log-raw wpt-full-logs/${{ env.NAME }}/${{ matrix.chunk_id }}.log \
            --log-wptreport wpt-full-logs/${{ env.NAME }}/wptreport/${{ matrix.chunk_id }}.json \
            --log-raw-stable-unexpected wpt-filtered-logs/${{ env.NAME }}/${{ matrix.chunk_id }}.log \
            --filter-intermittents wpt-filtered-logs/${{ env.NAME }}/${{ matrix.chunk_id }}.json \
            ${{ inputs.wpt-args }}
```

```yaml
      - name: Download full logs
        if: ${{ !cancelled() }}
        uses: actions/download-artifact@v8
        with:
          name: wpt-full-logs-${{ env.NAME }}
          path: full-results
      - name: Compute live pass rate
        if: ${{ !cancelled() }}
        run: |
          python etc/ci/wpt_pass_rate.py \
            --reports-dir full-results/${{ env.NAME }}/wptreport \
            --expected-revision ${{ github.sha }} \
            --run-id ${{ github.run_id }} \
            --output-markdown wpt-live-${{ env.NAME }}.md \
            --output-json wpt-live-${{ env.NAME }}.json
          cat wpt-live-${{ env.NAME }}.md >> "$GITHUB_STEP_SUMMARY"
      - name: Upload live pass-rate report
        if: ${{ !cancelled() }}
        uses: actions/upload-artifact@v7
        with:
          name: wpt-live-report-${{ env.NAME }}
          path: |
            wpt-live-${{ env.NAME }}.md
            wpt-live-${{ env.NAME }}.json
      - name: Report results
        if: ${{ !cancelled() }}
        run: |
          etc/ci/report_aggregated_expected_results.py \
            --tag="${{ env.NAME }}-wpt" \
            results/${{ env.NAME }}/*.json
        env:
          GITHUB_CONTEXT: ${{ toJson(github) }}
          GITHUB_TOKEN: ${{ secrets.GITHUB_TOKEN }}
          RESULTS: ${{ toJson(needs.*.result) }}
```

#### B.4 New `wpt.yml` targeted workflow (P9.1)

```yaml
name: WPT

on:
  workflow_dispatch:
    inputs:
      platform:
        description: "Which platform to test"
        required: true
        default: "both"
        type: choice
        options: ["linux", "windows", "both"]
      profile:
        required: true
        default: "checked-release"
        type: choice
        options: ["checked-release", "release", "production", "debug"]
      wpt-args:
        default: ""
        required: false
        type: string
      number-of-wpt-chunks:
        default: 20
        required: false
        type: number

jobs:
  linux:
    if: ${{ inputs.platform == 'linux' || inputs.platform == 'both' }}
    uses: ./.github/workflows/linux.yml
    with:
      profile: ${{ inputs.profile }}
      wpt: true
      wpt-args: ${{ inputs.wpt-args }}
      number-of-wpt-chunks: ${{ inputs.number-of-wpt-chunks }}
    secrets: inherit

  windows:
    if: ${{ inputs.platform == 'windows' || inputs.platform == 'both' }}
    uses: ./.github/workflows/windows.yml
    with:
      profile: ${{ inputs.profile }}
      wpt: true
      wpt-args: ${{ inputs.wpt-args }}
    secrets: inherit
```

### C. Python reference implementations

#### C.1 `etc/ci/check_wpt_evidence.py`

```python
#!/usr/bin/env python3
"""Fail a GitHub Actions run when required WPT evidence artifacts are missing.

This is a gate, not a reporter. It inspects only the artifacts produced by the
current workflow run. It never runs tests and never edits expectations.
"""

from __future__ import annotations

import argparse
import json
import os
import sys
import urllib.parse
import urllib.request

API_ROOT = "https://api.github.com"


def _get(url: str, token: str) -> dict:
    request = urllib.request.Request(
        url,
        headers={
            "Accept": "application/vnd.github+json",
            "Authorization": f"Bearer {token}",
            "X-GitHub-Api-Version": "2022-11-28",
            "User-Agent": "servo-wpt-evidence-gate",
        },
    )
    with urllib.request.urlopen(request, timeout=30) as response:
        return json.load(response)


def list_artifacts(repo: str, run_id: str, token: str) -> set[str]:
    names: set[str] = set()
    page = 1
    while True:
        query = urllib.parse.urlencode({"per_page": 100, "page": page})
        payload = _get(
            f"{API_ROOT}/repos/{repo}/actions/runs/{run_id}/artifacts?{query}",
            token,
        )
        artifacts = payload.get("artifacts", [])
        names.update(
            artifact["name"] for artifact in artifacts if not artifact.get("expired")
        )
        if len(artifacts) < 100:
            break
        page += 1
    return names


def required_artifacts(event: str) -> list[str]:
    if event == "pull_request":
        return ["wpt-full-logs-linux", "wpt-live-report-linux"]
    return [
        "wpt-full-logs-linux",
        "wpt-live-report-linux",
        "wpt-full-logs-windows",
        "wpt-live-report-windows",
    ]


def main() -> int:
    parser = argparse.ArgumentParser(description="Require WPT evidence artifacts for a run")
    parser.add_argument("--repo", required=True, help="owner/name")
    parser.add_argument("--run-id", required=True)
    parser.add_argument("--event", required=True)
    parser.add_argument(
        "--token",
        default=os.environ.get("GH_TOKEN") or os.environ.get("GITHUB_TOKEN"),
    )
    parser.add_argument(
        "--dry-run-json",
        help="Read an artifacts payload from a file instead of calling the API",
    )
    args = parser.parse_args()

    if args.dry_run_json:
        with open(args.dry_run_json, encoding="utf-8") as handle:
            payload = json.load(handle)
        names = {
            artifact["name"]
            for artifact in payload.get("artifacts", [])
            if not artifact.get("expired")
        }
    else:
        if not args.token:
            print("error: GH_TOKEN or GITHUB_TOKEN is required", file=sys.stderr)
            return 2
        names = list_artifacts(args.repo, args.run_id, args.token)

    required = required_artifacts(args.event)
    missing = [name for name in required if name not in names]

    print(f"Event: {args.event}")
    print(f"Run: {args.repo}#{args.run_id}")
    print("Artifacts:")
    for name in sorted(names):
        print(f"  - {name}")

    if missing:
        print("\nMISSING required WPT evidence:", file=sys.stderr)
        for name in missing:
            print(f"  - {name}", file=sys.stderr)
        return 1

    print("\nAll required WPT evidence artifacts are present.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
```

#### C.2 `etc/ci/wpt_scope_report.py` (baseline)

```python
#!/usr/bin/env python3
"""Measure declared vs executed WPT tests and apply `include.ini` filtering.

This mirrors `wptrunner.manifestinclude.IncludeManifest` inheritance without
importing wptrunner (the report job does not install the WPT Python deps).
"""

from __future__ import annotations

import argparse
import json
import sys
from collections import Counter, defaultdict
from pathlib import Path


class IncludeNode:
    def __init__(self, name: str, parent: "IncludeNode | None", skip: str | None = None):
        self.name = name
        self.parent = parent
        self.skip = skip
        self.indent = -1
        self.children: dict[str, IncludeNode] = {}

    def add_child(self, name: str, indent: int) -> "IncludeNode":
        child = IncludeNode(name, self)
        child.indent = indent
        self.children[name] = child
        return child


def parse_include_ini(path: Path) -> IncludeNode:
    root = IncludeNode("", None, skip="true")
    stack = [root]
    for raw in path.read_text(encoding="utf-8").splitlines():
        line = raw.rstrip()
        stripped = line.strip()
        if not stripped or stripped.startswith("#"):
            continue
        indent = len(line) - len(line.lstrip())
        if stripped.startswith("[") and stripped.endswith("]"):
            name = stripped[1:-1].strip()
            while len(stack) > 1 and stack[-1].indent >= indent:
                stack.pop()
            stack.append(stack[-1].add_child(name, indent))
        elif stripped.startswith("skip:"):
            stack[-1].skip = stripped.split(":", 1)[1].strip().lower()
    return root


def included(node: IncludeNode, url: str) -> bool:
    path = url.split("?", 1)[0].split("#", 1)[0]
    parts = [part for part in path.split("/") if part]
    current = node
    for part in parts:
        if part in current.children:
            current = current.children[part]
        else:
            break
    cursor: IncludeNode | None = current
    while cursor is not None:
        if cursor.skip is not None:
            return cursor.skip != "true"
        cursor = cursor.parent
    return True


def normalize_test(value) -> str:
    if isinstance(value, dict):
        return str(value.get("test") or value.get("name") or value.get("url") or "")
    return str(value)


def analyze(log_dir: Path, manifest: IncludeNode) -> dict:
    per_chunk: dict[str, dict] = {}
    for path in sorted(log_dir.glob("*.log")):
        chunk = path.stem
        entry = per_chunk.setdefault(
            chunk,
            {
                "declared": 0,
                "included": 0,
                "started": 0,
                "ended": 0,
                "statuses": Counter(),
                "declared_suites": Counter(),
                "included_suites": Counter(),
                "started_suites": Counter(),
            },
        )
        with path.open(encoding="utf-8", errors="ignore") as handle:
            for line in handle:
                try:
                    record = json.loads(line)
                except json.JSONDecodeError:
                    continue
                action = record.get("action")
                if action == "suite_start":
                    for test in record.get("tests") or []:
                        url = normalize_test(test)
                        if not url:
                            continue
                        suite = url.lstrip("/").split("/", 1)[0] or "root"
                        entry["declared"] += 1
                        entry["declared_suites"][suite] += 1
                        if included(manifest, url):
                            entry["included"] += 1
                            entry["included_suites"][suite] += 1
                elif action == "test_start":
                    url = normalize_test(record.get("test") or "")
                    suite = url.lstrip("/").split("/", 1)[0] or "root"
                    entry["started"] += 1
                    entry["started_suites"][suite] += 1
                elif action == "test_end":
                    entry["ended"] += 1
                    entry["statuses"][record.get("status", "UNKNOWN")] += 1
    return per_chunk


def to_markdown(per_chunk: dict) -> str:
    lines = [
        "# WPT Scope Report",
        "",
        "This report compares the tests declared by each WPT chunk with the tests",
        "that actually started and finished, and applies `tests/wpt/include.ini`.",
        "It is diagnostic only; it does not change expectations.",
        "",
        "| Chunk | Declared | Included by include.ini | Started | Ended | Terminal statuses |",
        "|---|---:|---:|---:|---:|---|",
    ]
    for chunk in sorted(per_chunk, key=lambda value: (len(value), value)):
        entry = per_chunk[chunk]
        statuses = ", ".join(f"{k}: {v}" for k, v in entry["statuses"].most_common())
        lines.append(
            f"| {chunk} | {entry['declared']:,} | {entry['included']:,} | "
            f"{entry['started']:,} | {entry['ended']:,} | {statuses or '-'} |"
        )
    lines.append("")
    return "\n".join(lines)


def main() -> int:
    parser = argparse.ArgumentParser(description="Measure WPT declared vs executed scope")
    parser.add_argument("--logs-dir", required=True)
    parser.add_argument("--include-ini", default="tests/wpt/include.ini")
    parser.add_argument("--output-markdown")
    parser.add_argument("--output-json")
    args = parser.parse_args()

    logs_dir = Path(args.logs_dir)
    if not logs_dir.exists():
        print(f"error: logs directory not found: {logs_dir}", file=sys.stderr)
        return 2

    manifest = parse_include_ini(Path(args.include_ini))
    per_chunk = analyze(logs_dir, manifest)
    markdown = to_markdown(per_chunk)

    if args.output_markdown:
        Path(args.output_markdown).write_text(markdown, encoding="utf-8")
    else:
        print(markdown)

    if args.output_json:
        payload = {
            chunk: {
                key: dict(value) if isinstance(value, Counter) else value
                for key, value in entry.items()
            }
            for chunk, entry in per_chunk.items()
        }
        Path(args.output_json).write_text(
            json.dumps(payload, indent=2) + "\n", encoding="utf-8"
        )

    return 0


if __name__ == "__main__":
    sys.exit(main())
```

### D. Documentation text to add

#### D.1 `docs/embedding/AUDIT_2026-12-08.md` (content)

```markdown
# Servo — WPT & CI Audit Addendum (2026-12-08)

Branch: `private-search-isolation` · HEAD: `059ce4f5783527b70d3c57080b649ddf71b64139`
Repo: `peter14l/servo` · Audit type: read-only / CI-artifact based

## 0. Snapshot

| Item | Value |
|---|---|
| Latest commit / push | `059ce4f5` — 2026-12-03T12:53:58Z commit, 12:55:17Z push |
| What the latest push ran | Only `Native Windows Browser Build` (`47110379921`), job `Build Native Windows Browser (x86_64)` — success |
| Did the latest push run WPT? | **No** |
| Last WPT run | `46137178832` — `Main` manual dispatch — 2026-11-28T10:52Z — commit `9e666375` |
| Distance from HEAD | WPT ran on a commit **23 commits behind** current HEAD |
| Platform of last WPT | **Linux only** (Windows WPT job skipped) |
| Last Windows WPT execution | **None found** (0 standalone runs; `wpt` job skipped in recent `Windows` runs) |

## 1. What actually ran on the latest push

The push only triggered `.github/workflows/windows-browser.yml`. Run `47110379921`
was green, but it is a build-artifact check: it proves the WinUI shell compiles, not
web conformance.

`Main` does not run on pushes to `private-search-isolation`; it triggers on `push` to
`main`, `pull_request` (`linux-unit-tests lint`), `merge_group`, and `workflow_dispatch`.

## 2. The last WPT run (the only live conformance evidence)

- Run: https://github.com/peter14l/servo/actions/runs/46137178832
- Workflow: `Main` · event: `workflow_dispatch` · conclusion: `success` · ~1h21m
- Dispatch: `python ./python/servo/try_parser.py fail-fast full`
- Command shape: `./mach test-wpt --bin servo/servoshell --profile checked-release
  --processes $(nproc) --timeout-multiplier 2 --total-chunks 20 --this-chunk N ...`

### Measured results

| Metric | Count |
|---|---:|
| Recorded top-level test results | 2,080 |
| — `SKIP` | 1,854 |
| — `OK` | 225 |
| — `TIMEOUT` | 1 |
| Subtests `PASS` | 3,312 |
| Subtests `FAIL` | 352 |
| Subtests `ERROR` | 103 |
| **Unexpected results** | **0** |

### Caveat

Each chunk declared ~3,003 candidate tests but only ~104 executed. The default run is
filtered by `tests/wpt/include.ini` (root `skip: true`, selected directories re-enabled).
This is an inclusion-filtered subset, **not** a full-suite pass rate. "0 unexpected"
is a stability signal for the executed subset only.

### Windows WPT

`windows.yml` gates the `wpt` job on `inputs.wpt`; the `full` preset never enables it.
`Windows WPT Tests` has zero standalone runs. There is **no Windows WPT execution
evidence**.

## 3. Static baseline (not a live pass rate)

`tests/wpt/meta`: 18,774 `.ini` files; 146,706 `expected: FAIL`; 2,609 `ERROR`;
2,388 `TIMEOUT`; 2,473 `NOTRUN`; 32 `CRASH`; 0 `expected: SKIP`.

These are accumulated expectations, not executed results. They must not be presented as
a conformance percentage.

## 4. Revised conformance verdict

The scorecard does not improve from this run. The latest push proves a Windows build,
not browser-class conformance. C1 (web conformance) remains **★★☆☆☆** until a full,
unfiltered, per-platform live pass rate exists.

## 5. Recommendations (tracked in `WPT_CI_GATING_PLAN.md`)

1. Run a Linux WPT smoke gate on PRs (4 chunks) and full Linux WPT on main/merge queue.
2. Enable Windows WPT in the `full` preset and make it a required main gate.
3. Publish per-platform live pass rates (`wpt-live-report-*`) pinned to the run SHA.
4. Add a WPT evidence gate that fails a run missing the required artifacts.
5. Measure and document the `include.ini` declared-vs-executed gap.
6. Re-run WPT on the current branch/HEAD and record the run ID.
7. Keep static expectations and live execution clearly separated in every report.

## 6. Verification matrix

| Claim | State | Evidence |
|---|---|---|
| Latest push build succeeded | **PASSED** | run `47110379921` |
| WPT ran on latest push | **FAILED** | no WPT job in that run |
| Last WPT run succeeded | **PASSED** | run `46137178832` |
| Last WPT was on current HEAD | **FAILED** | ran on `9e666375`, 23 commits behind |
| Last WPT covered Windows | **NOT_RUN** | `wpt` job skipped; 0 standalone runs |
| Last WPT was full-suite | **NOT_RUN (subset)** | ~2,080 recorded of ~3,003/chunk declared |
| Zero unexpected results in executed subset | **PASSED** | 0 unexpected; filtered logs empty |
| Full-platform live pass rate | **BLOCKED** | no such run exists |
| Local build / local WPT execution | **NOT_RUN** | this audit is read-only |
```

#### D.2 `PRODUCTION_REPORT.md` section to add

```markdown
## WPT & CI status (2026-12-08)

- Latest push `059ce4f5` ran only `Native Windows Browser Build` (`47110379921`);
  **no WPT**.
- Last WPT `46137178832` (2026-11-28) ran on `9e666375`, **23 commits behind** HEAD,
  Linux only; Windows WPT was skipped.
- The recorded subset was 2,080 results (1,854 `SKIP`, 225 `OK`, 1 `TIMEOUT`;
  3,312 subtest `PASS` / 352 `FAIL` / 103 `ERROR`), **0 unexpected**. This is an
  inclusion-filtered subset, **not** a full-suite pass rate.
- See `docs/embedding/AUDIT_2026-12-08.md` and
  `docs/embedding/WPT_CONFORMANCE_BASELINE.md`.
- CI gating and Windows WPT are tracked in `docs/embedding/WPT_CI_GATING_PLAN.md`.
```

#### D.3 `docs/embedding/WPT_CONFORMANCE_BASELINE.md` section to add

```markdown
## Live execution status

> This section is the live-execution counterpart to the static recount above. The two
> must not be conflated.

| Item | Value |
|---|---|
| Latest main WPT run | `<run-id>` |
| Commit SHA | `<sha>` |
| Linux | `<executed / skipped>` |
| Windows | `<executed / skipped>` |
| Assertion pass rate | `<x>% (<pass>/<total>)` |
| Harness `OK` rate | `<x>% (<ok>/<total>)` |
| Unexpected results | `<count>` |
| Artifacts | `wpt-live-report-linux`, `wpt-live-report-windows` |

The default run is filtered by `tests/wpt/include.ini`. See
`docs/embedding/WPT_COVERAGE_SCOPE.md` for the declared-vs-executed scope.
```

#### D.4 `docs/embedding/PRODUCTION_READINESS.md` C1 evidence row

```markdown
| C1 Web conformance | ★★☆☆☆ | No full-suite, per-platform live pass rate exists. Last executed evidence is run `<run-id>` on `<sha>` (Linux, inclusion-filtered subset; Windows `<executed/skipped>`). Static `tests/wpt/meta` expectations are **not** a pass rate. |
```

### E. Tracker change-log template

```markdown
| 2026-12-08 | P1.1 | `NOT_RUN` → `DONE` | `abc1234` | Added `linux-pr` preset |
| 2026-12-08 | P1.1 | `DONE` → `PASSED` | `local=python -m unittest servo.try_parser` | All parser tests pass |
| 2026-12-09 | P8.3 | `IN_PROGRESS` → `PASSED` | `run=123456 job=Windows / WPT sha=abc1234 artifact=wpt-live-report-windows` | Windows WPT executed 5 chunks |
```

### F. Handoff prompt for a fresh AI session

Copy this into a new session to continue the plan without the surrounding conversation:

```text
You are executing docs/embedding/WPT_CI_GATING_PLAN.md in E:\servo.

Rules:
- Read §2 (non-negotiable rules) and §6 (progress tracker) first.
- Pick the lowest-phase ticket whose state is NOT_RUN and whose dependencies are DONE/PASSED.
- Mark it IN_PROGRESS, read only its listed files, apply exactly the Change, run the Verify
  commands, commit, mark DONE, push, and update the tracker.
- Do not mark PASSED without a CI run ID and SHA.
- Do not edit tests/wpt/meta/** or tests/wpt/include.ini to make a gate green.
- Do not add --always-succeed or continue-on-error to a verification path.
- Stop at human gates G0–G4. Do not merge to main or force-push.
- If a file anchor has drifted, mark the ticket BLOCKED; do not improvise a refactor.

Start with P0.1 (create the wpt-ci-gating branch from origin/main), then P0.2, P0.3, P0.4,
P1.1, P1.2, P1.3, P1.4. Report the tracker state and the next ticket at the end.
```

---

## 13. Related work not in this plan

These are the broader audit findings. They are **not** executed here, but they must not
be forgotten when the WPT gates go green.

| Workstream | Why it matters | Pointer |
|---|---|---|
| Windows compat hacks | Injected polyfills/site hacks in `ports/windows/csharp/Controls/ServoViewportHost.cs` and `ports/windows/src/servo_view_host.cpp` are a top P0 correctness/security risk | Main audit, W3 |
| Sandbox / process isolation | `multiprocess`, `sandbox`, `origin_isolation` default false in `components/config/opts.rs`; not browser-grade | Main audit, W2 |
| GC prefs | `components/config/prefs.rs` documents incremental GC as unsafe without pre-barriers; the pref contradiction must be resolved | Main audit, W2/W5 |
| Performance gate | No CI performance regression gate; bencher runs are not a hard gate | Main audit, W5 |
| Fuzzing | Limited fuzzing coverage; no continuous fuzz target gate | Main audit, W5 |
| C API stability | Pre-1.0 C API; ABI stability policy still maturing | `docs/embedding/ABI_STABILITY.md` |
| DRM / accessibility | DRM and accessibility gaps vs Blink/WebKit/CEF | `docs/embedding/MEDIA_AND_DRM_DESIGN.md`, `docs/embedding/ACCESSIBILITY_AND_PRINTING.md` |

A green WPT evidence gate means "we now measure and publish the subset honestly". It does
not mean "Servo is production-ready or browser-class".
```
