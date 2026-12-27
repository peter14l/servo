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
- Landed: `handle_registry` coverage across all core C API handles including `WebView`, `ServoPreferences`, `ServoUserScript`, and `ServoUserStyleSheet`, plus table-driven and double-free tests (`tests/capi/c/test_api.c`), and `fuzz_cookie_parse` (`fuzz/`).
- Decide long-term API policy for cert bypass (remove from production builds vs. debug-only compile gate).

**Verification**
- C API unit/integration tests + ASAN/UBSAN fuzz smoke in CI nightly
- No new crashes on malformed inputs corpus

### Batch 3 — Security architecture defaults (in progress)
**Priority:** Critical  
**Changes**
- Default-on sandbox/multiprocess where supported; clear capability reporting (`servo_capi_is_sandboxing_supported`, `servo_options_set_sandbox` fail-closed on unsupported targets).
- Windows sandbox Job Object & mitigation hardening (`JOB_OBJECT_LIMIT_ACTIVE_PROCESS | JOB_OBJECT_LIMIT_DIE_ON_UNHANDLED_EXCEPTION | JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE`, `JobObjectBasicUIRestrictions`, `ProcessImageLoadPolicy`, `ProcessChildProcessPolicy`, and Tier 2 token privilege-disable + Low Integrity SID lockdown in `components/servo/servo.rs`); AppContainer/broker profile remains tracked in `WINDOWS_SANDBOX_DESIGN.md`.
- Network/cookie/storage isolation fixes: propagated top-level CHIPS `partition_key` into `Set-Cookie` handling (`components/net/cookie.rs`, `components/net/http_loader.rs`) with regression test `test_partitioned_cookie_cross_site_set_and_send`, plus `parse_origin_agent_cluster_header`, `parse_coop_same_origin`, and `is_nosniff_header` wired through `Response`/`Metadata` (`components/shared/net/`, `components/net/http_loader.rs`), `ScriptThread`, and `Constellation` (`origin_agent_clustered_origins`).

**Verification**
- `cargo test --all-targets` (CI), C API integration tests, and Windows browser build

### Batch 4 — Compatibility & stability scale-up (in progress)
**Priority:** High  
**Changes**
- Added `ci-scripts-tests` job in `.github/workflows/ci.yml` to run WPT evidence/pass-rate/scope unit tests (`etc/ci/tests/`).
- Added rapid handle-churn, soak (`test_capi_soak_handle_lifecycle`), version/platform contract, and invalid-arg/handle-registry guard tests (`tests/capi/c/test_api.c`), plus Windows `org.servo.content` AppContainer profile helper (`components/servo/servo.rs`) and `ios-spike.yml` (`aarch64-apple-ios` check).
- Remaining: top-site/app corpus CI smoke, WPT suite threshold gating, and 24h soak/leak/perf budgets.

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
