# Blink/WebKit/CEF-Class Production Plan (Servo)

Status: **working plan** (execution started)  
Target: Blink/WebKit/CEF-class general-purpose embeddable engine  
Scope: this fork (`peter14l/servo`, branch lineage from `wpt-ci-gating`)

## Reality check (baseline)

Servo is currently a prototype engine (README) and is **not** production ready by its own embedding assessment (`PRODUCTION_READINESS.md`). Reaching Blink/WebKit/CEF-class general-purpose parity is a multi-year, large-team program. This plan therefore uses phased gates: each batch must leave the tree in a shippable/diagnosable state and produce measurable evidence.

## Program gates

| Gate | Definition | Exit evidence |
|---|---|---|
| G0 Baseline | Reproducible CI/security signals and known-risk inventory | Required PR checks, dependency audit workflow, baselines published |
| G1 Controlled embedding beta | Safe for app-controlled embedding on selected desktop platforms | FFI contract tests/fuzz, no known critical FFI/sandbox escapes in supported config, crash telemetry |
| G2 Public-web desktop beta | Untrusted web content on Linux/macOS/Windows (supported configs) | Site isolation hardening, sandbox defaults, WPT/perf/soak thresholds |
| G3 Mobile/embedded production | Android/iOS/OHOS production embedding tracks | Platform SDKs, lifecycle/a11y/IME, sandbox/process model, CI/device farms |
| G4 General-purpose parity | CEF/Blink-class feature/conformance breadth | Compatibility/security/perf parity targets met, stable API/ABI, release ops |

## Batch execution (4-5 batches, pushed incrementally)

### Batch 1 — Critical safety/CI hardening (completed locally / pushed branch)
**Priority:** Critical/High  
**Changes**
- Fix reachable panic/unwrap hazards in C API delegate/build paths (`ffi/capi/webview_delegate.rs`, `ffi/capi/webview.rs`) by returning controlled null/error behavior instead of panicking.
- Add scheduled + PR/manual dependency/security audit workflow for `cargo deny` (defense-in-depth; does not replace full lint/tidy).
- Record this plan and batch status in-repo.

**Verification**
- Static check: removed reachable `unwrap()`/`expect()` panic sites in changed C API paths
- `cargo test -p servo-capi-tests --locked` (CI/local when toolchain available)
- `cargo deny check advisories bans licenses sources` in workflow
- Existing lint/tidy/CI workflows remain green

**Risk:** Low (localized FFI defensive changes + additive workflow)

### Batch 2 — FFI contract & security-signal hardening (in progress)
**Priority:** Critical/High  
**Changes (landed in PR #17)**
- Make dangerous TLS cert-bypass option explicit `INSECURE / DEBUG ONLY` in C API docs and emit runtime warning when enabled.
- Gate cert-bypass enablement behind explicit env opt-in (`SERVO_ALLOW_INSECURE_CERTS=1|true|yes`); otherwise refuse and keep validation enabled.
- Add Dependabot updates for GitHub Actions.
- Mark `deny.toml` advisory ignores as explicit burn-down backlog.
- Add scheduled/manual/PR-path `cargo deny` security-audit workflow (Batch 1 PR #16).

**Remaining in Batch 2**
- Audit all `ffi/capi` exports for null/size/thread/ownership/panic contracts; add table-driven tests for invalid args.
- Add libFuzzer/oss-fuzz style harnesses for URL/request/header/cookie/JS-eval boundary inputs and capi struct parsing.
- Decide long-term API policy for cert bypass (remove from production builds vs. debug-only compile gate).

**Verification**
- C API unit/integration tests + ASAN/UBSAN fuzz smoke in CI nightly
- No new crashes on malformed inputs corpus

### Batch 3 — Security architecture defaults
**Priority:** Critical  
**Changes**
- Default-on sandbox/multiprocess where supported; clear capability reporting.
- Windows sandbox design implementation track (broker/AppContainer) or hard "unsupported for untrusted content" runtime gate.
- Network/cookie/storage isolation fixes (CHIPS partition key propagation, SameSite/partition correctness) with WPT/regression tests.

**Verification**
- WPT cookie/storage/fetch subsets; platform sandbox tests; manual threat-model checklist

### Batch 4 — Compatibility & stability scale-up
**Priority:** High  
**Changes**
- Establish top-site/app corpus and CI smoke (crash-free, load, input, navigation).
- Drive priority WPT suites to published thresholds per platform (DOM/events/fetch/layout/forms/navigation/storage).
- Add 24h soak, leak, and perf budgets (Speedometer/startup/memory) with regression gates.

**Verification**
- Dashboarded trend lines; threshold gates for release candidates

### Batch 5 — Platform/productization (parallel tracks)
**Priority:** High (long tail)  
**Changes**
- Android embedding SDK packaging + lifecycle/a11y/IME/process model.
- Windows production embedding hardening; macOS/Linux packaging.
- iOS spike -> port decision -> implementation program (separate funded track).
- API stabilization to `servo-capi` 1.0 RC (compat tests, migration docs, signed releases/SBOM).

**Verification**
- Per-platform beta criteria, signed release artifacts, support/SLA policy

## Immediate next actions after Batch 1
1. Run/observe CI for Batch 1 branch/PR.
2. Start Batch 2 with an FFI export inventory (machine-generated) and invalid-input tests.
3. Triage dependency ignores in `deny.toml` with upgrade PRs in small groups.

## Notes
- This file is a planning/control artifact; it does not claim conformance or security guarantees.
- "Blink/WebKit/CEF-class" requires sustained multi-team investment; batches prioritize risk reduction and measurable progress.
