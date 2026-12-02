# Native CI test placement

Run each test on the cheapest GitHub-hosted runner that can execute the compiled code under test.
Do not add a second operating system for confidence. Dual-OS is required only when the runtime or
`#if` slice is actually different.

Ten minutes per job is a soft performance target. Native app builds and launch checks may need
longer bounded job and step timeouts so healthy work and cleanup can finish. Calibrate those caps
from hosted timings and confirmed timeout cancellations; a larger cap does not establish that
the performance target has been met.

## Workflow layout

`native-contract-tests.yml` is the entry workflow. It keeps `produce`, `verify`, the portable Swift
and .NET jobs, patch coverage, and the required `Tests` gate, and it calls one reusable workflow per
platform group with `workflow_call`: `native-swift-ui.yml`, `native-swift-periphery.yml`,
`native-android.yml`, `native-apple-apps.yml`, and `native-dotnet-apps.yml`. Each caller passes the
`verify` outputs its group reads as inputs, and runs only when the candidate diff can affect that
group (see [Group routing](#group-routing)). Placement rules below name jobs, not files; find a job's
file with `grep -l '^  <job>:' .github/workflows/native-*.yml`.

## Default placement

| Workload                                                                                             | Runner           | Why                                                                                |
| ---------------------------------------------------------------------------------------------------- | ---------------- | ---------------------------------------------------------------------------------- |
| Portable .NET (`Voucha.DotNet.sln`), Core patch coverage, .NET DTO parity                            | `ubuntu-latest`  | Same test code, no meaningful Linux-vs-macOS branches                              |
| Portable Swift core + `test-support`                                                                 | `ubuntu-latest`  | FoundationNetworking, Glibc sockets, Linux cookie storage, `swift-crypto`          |
| Swift core full suite (including portable tests), Darwin/Security slice, core LCOV, Swift DTO parity | `macos-latest`   | Full core suite exercises Darwin `URLSession`, Security/Keychain, `xcrun llvm-cov` |
| Swift UI, Periphery, Android Skip, macOS app smoke                                                   | `macos-latest`   | SwiftUI, Xcode, a logged-in macOS GUI session, and Skip host tools                 |
| Android encrypted cookie restart instrumentation                                                     | `ubuntu-latest`  | Runs the candidate Android APKs on one API 35 Google APIs emulator with KVM        |
| iOS Simulator app launch smoke                                                                       | `macos-latest`   | Generated Xcode project, iOS Simulator SDK, and actual app launch                  |
| Swift Android core compile                                                                           | `ubuntu-latest`  | Cross-compile in the pinned Swift container                                        |
| .NET MAUI App tests and Mac Catalyst smoke                                                           | `macos-latest`   | MAUI workload and Mac Catalyst RID                                                 |
| Mac Catalyst GUI preflight                                                                           | `macos-latest`   | One Debug Appium Mac2 session on the production notification shell                 |
| .NET Windows local-image decoder                                                                     | `windows-latest` | `#if WINDOWS` WinRT `BitmapDecoder` and `BitmapEncoder` implementation             |
| .NET Windows language-model surface                                                                  | `windows-latest` | Pinned Windows App SDK 1.8 WinMD admission and answer-headroom probe               |

The Swift UI CI build and test shards both use `macos-latest` with the selected Xcode. The build
shard compiles the complete coverage-enabled test product and transfers only its test bundle,
resource bundles, and SwiftPM test metadata. The test shard verifies the run, candidate, toolchain,
architecture, package lock, and archive before `swift test --skip-build` executes the same suite
and exports the existing UI LCOV artifact. Both shards are required by the aggregate `Tests` gate.
The build job has a 13-minute cap and its compile step has a 10-minute cap, allowing headroom
above observed successful hosted durations while retaining explicit deadlines.
The `Swift Periphery (production)` job has a 25-minute cap for the macOS app build and scan.
The `Swift core explicit target imports` job has a 15-minute cap and compiles the core test
targets to check their declared dependencies.

The iOS root-shell shard also executes the hosted UIKit mutation-challenge presentation tests.
They keep an existing list editor modal open during challenge/replay, cover cancellation and
full-screen presentation, and fence shared-broker ownership across windows. These platform tests
use an inert provider boundary instead of loading the external Turnstile SDK. The existing iPhone
test-products build includes their unit-test target; the shard requires all seven selected tests
(root launch plus six presentation cases) to pass without skips.

The Android host-test shard installs only the matching Swift 6.3.3 host compiler after verifying
Xcode 26.6. Its archive preparation verifies and seeds the pinned Skip binary for SwiftPM; it
never installs the Android SDK, NDK, or Swift 6.4 cross-compiler. Frozen package resolution uses
that same verified host compiler and rejects a binary-artifact download after preparation.
Host-only archive seeding has its own small helper; the full Android materializer and its cache
inputs stay independent of host setup edits. Both helpers use the same explicit Skip pins, checked
by a regression. This duplicates four pin declarations to preserve the actual dependency boundary;
it does not guarantee cache availability or an under-ten-minute APK job.
The test-library shard retains the Swift 6.4 Android SDK and its pinned NDK, builds the Android
test runner, verifies its compatibility link, and builds the test libraries and harness. It does
not build an APK or launch an emulator, so it needs no Java or Android platform/build-tools setup.

The Android app job (`Swift Android app`) runs `pre-push.sh --phase app` in one macOS job. Skip
prebuild, the Swift cross-compilation of the native product, the Kotlin libraries, and both APKs
(`:app:assembleDebug :app:assembleDebugAndroidTest`) all come from a single Gradle invocation, with
`org.gradle.parallel=true` so independent Kotlin library work does not serialize behind native
Swift. The job verifies the native ABI and uploads the exact APKs consumed by the cookie restart
job. Host Swift tests stay in their own job (`VOUCHA_SKIP_ANDROID_HOST_SWIFT_TEST=1`).

This replaces a chain of three serial macOS jobs (native dependency, native producer, app
consumer) plus a Kotlin library producer beside them, introduced to chase the soft ten-minute
target. On run 43249213432 the chain was the critical path at about 28 minutes: the build step of
each serial job took only 3.9, 2.4 and 4.4 minutes, and the rest was repeated checkout, contract
preparation, Swift, archive and package-resolve setup plus pack, upload, download and restore of a
roughly 1.9 GB exact-run state archive. One job pays that setup once and has no state handoff. The
Gradle user-home and task-output caches restore and save as before (main pushes only). The job cap
is 35 minutes, a safety bound rather than evidence for the ten-minute target. The state-archive
and Kotlin cache CLIs and the producer and consumer `pre-push.sh` phases remain available but no
workflow job uses them.

Linux rows are the cheapest job that can run that work. They do not make a second OS optional when
Required dual-OS says that suite also compiles a different stack.

The Mac Catalyst path has two macOS jobs on pull requests and three on a merge group. The
rendered-page job verifies all twelve committed NuGet locks and runs the complete MAUI page test
suite. The Mac Catalyst GUI preflight builds the Debug app (no trimming, no AOT) on pull requests
and merge groups, so a pull request already compiles the Mac Catalyst app. The Release app job
(`dotnet-maui`) restores the locked graph and pinned SDK, workload, Xcode, and host RID, then runs
the full Release app build, including managed compilation, trimming, AOT, native linking, and
bundle creation. It runs on `merge_group` only: it is skipped on a pull request and on a `main`
push. Release-only and AOT-only breakage is therefore caught in the merge queue, not on the pull
request. The aggregate Tests gate accepts a skipped `dotnet-maui` only when the event is
`pull_request`; a merge group still requires it to succeed. Each job checks out and restores its
own exact candidate, and the NuGet cache key is shared and holds packages only, so no Debug and
Release build output mixes. No compiled state or source timestamps are transferred between jobs.

The macOS app smoke job builds the generated macOS app, then launches it with the existing
root-shell XCUITest. The build stays unsigned. The launch deletes that unsigned product and signs
ad hoc, with no Team ID, using `VouchaLaunchSmoke.entitlements`: sandbox and outgoing network
only. Associated domains, Sign in with Apple, and the team keychain group stay on the shipping
entitlements because they make an ad-hoc signature invalid. A preflight refuses to
continue when WindowServer is down or the runner user does not own the GUI console, and the job
requires exactly seven passed tests with nothing skipped: the root shell, one sidebar
navigation that opens Videos, leaves for News, and returns to the canonical video row from the
shared `--ui-testing-feed-flow` fixture, one sidebar navigation that opens Podcasts, leaves for
News, and returns to the canonical episode from `swift.integration.rss-feed-items.audio`, one
sidebar navigation that opens Posts, leaves for News, and returns to the canonical post from
`swift.posts.feed.default`, one source-creation flow that opens a created source from every
vertical, one email OTP sign-in that removes the signed-out control, and a Videos transport error followed
by the real Retry action and the canonical video row. The recovery case uses a synchronized,
one-shot local network failure; its successful response replays the unchanged canonical video
fixture. #80 stays open for the News tab: the pin lacks a matching Swift article feed fixture.
The web article fixture is not a substitute: its declared query and consumers differ, and its
payload represents video content. See [macOS app-shell flows](macos-app-shell-flows.md).

The iOS build jobs compile the arm64 test bundle for an available iPhone Simulator and the x86_64
app slice in parallel on `macos-latest`. The arm64 build has a 13-minute job cap and a
10-minute compile step cap. Xcode exports the arm64 tests as a portable
`.xctestproducts` bundle. Separate iPhone and iPad launch jobs download and verify that same
run/attempt/candidate/Xcode/SDK-bound artifact and execute it using `-testProductsPath` and
`test-without-building`; neither launch job recompiles. Each family boots one Simulator per job and runs its shards in turn
(see the next paragraph). The iPhone shards are the root shell with presentation tests, the Videos
tab, the email OTP sign-in, News, and the News transport tests. The job cap is 25 minutes, with a
7-minute cap on each iPhone launch step. The job caps were 12 minutes until the iPad sign-in leg
passed and was then cancelled during job cleanup at 12 minutes 5 seconds. Its test took 94 seconds;
the rest went to Simulator readiness, the artifact download, and about three minutes of cold
`xcodebuild` startup before the first test ran. The iPhone sign-in leg had reached 11.8 minutes. Each leg boots the manifest's simulator before contract
setup, then waits for `bootstatus` before unpacking, so the bundle extract does not compete with
CoreSimulator. The verify-and-unpack step has a 6-minute cap on the iPhone legs and the iPad job:
passing unpacks took 8 to 176 seconds across seven recent runs, and the former 3-minute cap failed
the iPhone News leg of run 44121822954 on a starved runner.
After `bootstatus`, the spawn gate checks the bundle ID, uninstalls any existing Voucha app, and
installs the verified `Voucha.app`. It requires `simctl launch` to report a numeric process ID
and stops that process before `xcodebuild`. The gate accepts a fresh Simulator where no copy
is installed. An uninstall failure stops the shard before install. Uninstall, install, and launch
share one 150-second budget. If the uninstall finishes and install or launch exhausts the budget,
the gate logs the overrun and `xcodebuild` still runs within the shard cap.
`simctl terminate` has its own 60-second budget, not what is left of the 150: across 140 passing
gates it took p50 4 s, p95 37 s, max 104 s, and when it hangs it does not return. A hung terminate
first checks whether the host process behind the launch pid still exists (`os.kill(pid, 0)`; a
Simulator app is an ordinary host process): a gone process logs `stopped-late` and the gate continues,
while a live, unsignalable, or unknown one counts as alive. Recovery uninstalls and reinstalls a
live app. Each operation can use up to 120 seconds within the 330-second cap for the whole gate.
In run 46835881389, uninstall took 112 seconds, leaving 8 seconds for reinstall under the old
shared recovery deadline. Reinstall can now use time left over from preflight. The gate logs
the failing operation and stops the shard if recovery fails or times out.
The 330-second cap fits inside the 7-minute iPhone and 9-minute iPad step caps. The gate no longer erases the Simulator: erase shuts the device down, so `xcodebuild` boots
it cold and repeats the data migration, which took the run 45036089782 iPad sign-in shard past its
9-minute cap (the gate ran 245 s, then the test runner bootstrapped 5 minutes after `xcodebuild`
started). A launch that returns no process id still fails. The Xcode launch timeout and a launch that reports no process id are the same readiness
failure: the test's launch window ended before the app process existed.
Just before the launch step, each iPhone leg and the iPad job run
`time xcrun lldb --batch --one-line version` under a 120-second `perl` alarm inside a 3-minute step cap. A failed or
slow warm logs a warning and the launch still runs. This warms LLDB and is a mitigation, not a confirmed root cause. In both launch timeouts seen
after the spawn gate passed (runs 43787557062 and 44046270155), `xcodebuild` sat 40 to 60 seconds
on its debugger-version snapshot (`IDELaunchParametersSnapshot`) right after "Launch". Passing runs
take about 3 seconds there. The stall spent the `XCUIApplication` launch budget before the app was
reinstalled. The logged warm duration tests the idea: if the warm stays at a few seconds and the
timeout recurs, drop the warm and look elsewhere. Neither the test nor the workflow retries a launch.
A different failure starts after the app is up: XCTest reports "Failed to get matching snapshots:
Timed out while evaluating UI query" during the first `root-shell` check. `waitForExistence`
polls with `existsNoRetry`, so one accessibility snapshot that does not return ends the wait
inside its 90-second budget (71.8 seconds in run 44105473901 on the iPhone root shell, 44.4
seconds in run 43794940647 on the iPad News flow, and both attempts of run 43794082897).
`LaunchSmokeTestCase.waitForLaunchReadiness` keeps polling through that one issue until the
budget runs out, then asserts with the number of snapshot timeouts. It retries the query, not the
launch or the test. The SpringBoard banner wait before a sign-in tap ends without failing the test,
because one SpringBoard snapshot took about 30 seconds in that same run; the assertion after the
tap still reports any banner that took the tap.
The launch jobs skip the candidate pnpm install, and a passing launch shuts its simulator down
before job cleanup.
Neither the iPhone legs nor the iPad job collect xcodebuild's verbose diagnostics. Each result
summary is still required, and a failed launch still uploads that summary plus a short simulator
log. Each iPhone leg requires exactly one passed, non-skipped test. The sign-in fixture accepts
only the typed email, code, and verification token, then `SessionManager.refresh` reads the
canonical identity fixture. That token stands in for the Turnstile widget the simulator cannot
complete. The sign-in leg taps the hittable `signed-out-sign-in` control, the leading compact
toolbar button rather than a grouped trailing action or another Sign In label, and still requires
Continue with Email within the existing 20 second wait.
The iPad job requires exactly one passed, non-skipped root-shell test on an available iPad
Simulator. Its job cap is 25 minutes, like the iPhone jobs, and each launch step cap is 9 minutes,
raised with user approval after a passing run still crossed 9 minutes. The iPad boots after Node.js setup, the
artifact download overlaps that boot, and the bundle extract waits until the simulator is ready.
The iPad launch then installs the same verified app, requires the same process id, and stops
that process before `xcodebuild`, with the same gate.
The x86_64 job stays one `xcodebuild` compile with a 12-minute job cap and a 9-minute compile
step cap. That step builds the whole app slice, so splitting it would not remove a second phase.
The native `Tests` fan-in requires both device-family launches and the x86_64 compile.
These launches do not prove cookie persistence, a live CAPTCHA, or sign-in on another platform.
Each launch receives the complete fixture checkout explicitly through the generated scheme and fails
closed when a fixture or Simulator is unavailable. Skipped cases and test retries are not accepted
as feed-flow or sign-in evidence. This is partial coverage of #77. The video-feed lane and the
iPad root shell do not close the parent. iPad feed flow, sign-in, and Catalyst remain outstanding.

Readiness has one deadline, 600 seconds from the boot command (the `Start` step writes the epoch,
the `Wait` step runs `bootstatus -b` under `perl` `alarm` for what remains, behind an 11-minute step
cap). Boot to ready took p50 178 s, p95 285 s, p99 359 s and max 454 s over 1,217 passing launch
jobs from 2026-11-15 to 2026-11-22; the slowest sat on `com.apple.locationd.migrator` for nearly
four minutes and finished. The former 4-minute cap started after the artifact download, so a
146-second download left run 45006025242 400 seconds and its iPad migration was still running at
6:41. A new Simulator device does not skip the migration: a freshly created device runs migrators
on its first boot as well. A stall past 600 seconds fails the job; nothing retries it.

Boot is the setup cost. In run 45000131817, with every download and extract moved ahead of the
boot, downloads fell to 2-15 s but the readiness wait took 85-142 s and setup stayed near 240 s per
job, against about 215 s before. Booting a Simulator takes about two minutes on these runners and
contention with other steps is not the cause, so there is one boot per job instead of one per
shard. The iPhone jobs are `shell-feed-transport` (News transport, root shell, feed) and
`sign-in-news`; the iPad jobs are `root-shell-news` and `sign-in`. Measured launch steps average
about 125 s for News transport, 175 s for feed, 230 s for the root shell, sign-in, and News, so the
groups are balanced near 8-9 minutes and 8 minutes of launches. Each shard is its own step with
`if: !cancelled()`, so every shard runs after an earlier failure, the failing step names the shard,
and the job fails at the end. The `ios-launch-shard` action runs one shard against the booted
Simulator, with a result bundle per shard. Each spawn gate removes the preceding app installation
before installing its verified product. The News transport shard runs first on the fresh Simulator.
A failed shard uploads its own `ios-launch-diagnostics` or `ipad-launch-diagnostics` artifact, named
by run, attempt, group, and shard through the `ios-launch-diagnostics` action. A final step shuts the
Simulator down.

The Mac Catalyst GUI preflight is a separate `macos-latest` job with a 10-minute limit. It builds
the Debug MAUI app and opens one Appium Mac2 session with the shared `--ui-testing-launch-smoke`
argument, the canonical `swift.my.identity.default` fixture, and
`native.my.email-preferences.default`. The session opens the production app shell, routes to
`/my/notification-settings`, requires the moderation switch to be enabled and on, toggles the
engagement switch, and requires the news-digest picker to be enabled. It counts only when all three
control assertions pass and nothing was skipped. Named assertion evidence is checked against the
verified native revision and producer pin; see [the evidence contract](native-shell-notification-evidence.md).
The other five notification controls, route focus, and the
one-announcement proof remain open. #60 stays open for those checks. The Debug fixture transport is
compiled out of Release. The MAUI Release job builds in the merge queue and runs linked page tests;
those are not this session.

Run `pnpm test` when changing native workflow routing or selected app tests. The quality command
and native test planners do not execute the Node contract assertions that check those selectors,
result predicates and fixture-root wiring.

## Shadow test planning on pull requests

Pull request runs also compute `no-mistakes tests plan` for the PR diff and compare it with the
full suite that already ran. This is advisory: the full suite still runs everywhere, every shadow
step uses `continue-on-error`, and `merge_group` and `push` runs never execute the step. The
`.github/actions/test-plan-shadow` action calls `scripts/test-plan-shadow.mjs`, which writes the
counts to the job summary and to a `test-plan-shadow-<label>` artifact, and reuses the
`pnpm install` that `prepare-native-contract` already ran.

| Label         | Job                 | Suites compared            | Results read          |
| ------------- | ------------------- | -------------------------- | --------------------- |
| `swift-core`  | `test-swift-core`   | `swift-clients/core/Tests` | none (plan size only) |
| `swift-ui`    | `test-swift-ui`     | `swift-clients/ui/Tests`   | none (plan size only) |
| `dotnet-core` | `dotnet-portable`   | `Voucha.Client.Core.Tests` | `dotnet test` TRX     |
| `dotnet-app`  | `dotnet-maui-tests` | `Voucha.Client.App.Tests`  | none (plan size only) |

`test-swift-core-linux` and `test-swift-android-host` are not shadowed: the first runs inside a
container with a tmpfs workspace, the second skips the candidate `pnpm install`, and the shadow step
must not add install time. The Swift jobs are plan-only because SwiftPM writes XCTest xunit output only for parallel runs and `--parallel` would change what runs. The portable .NET step passes `--logger trx`, which only adds a results file and selects no tests.

`no-mistakes tests audit` needs per-test-file execution traces (`executed_files`) that these suites
do not collect, so the script marks every observation `trace_complete: false`. The audit then reports
selection overlap but cannot prove a changed-code miss. The usable miss signal is
`failedMissedByPlan`: failed test classes that the planned command would not run. That is judged from the plan's `execution_targets` (a project or a `--filter` regex), not from the selected file list, because `--filter VouchaCoreTests` or `dotnet test <project>` runs more than the selected files. `unselectedTestFiles` is a file-selection statistic only. A plan that falls
back to the full suite (for example when `contracts/**` changes) selects everything and reports zero.

## Required dual-OS

Swift core portable tests run on Linux **and** macOS. That is not duplicate work:

- Linux compiles `FoundationNetworking` and the non-Security fallbacks (`AppAttestKeyStore` in-memory
  stub, Linux cookie storage). Failures such as URLProtocol header capture and `URLSession.download`
  illegal instruction only appear there.
- macOS compiles Darwin `URLSession`, Security/Keychain, and the `#if canImport(Darwin)` test
  methods. Core LCOV (`xcrun llvm-cov`) and Swift DTO parity stay on this job because they need
  that binary.

Darwin-only and Security-only tests are compiled out on Linux (`#if canImport(Darwin)` /
`#if canImport(Security)`). They are macOS-only, not a second copy of the Linux suite.

## Forbidden dual-OS

Portable .NET tests must not run on macOS. HttpClient and the Core suite do not change by OS in
this repository. Coverage and DTO parity are Linux-only extras on the same job, not a reason to
keep a second OS.

The Windows decoder test is a separate, changed-file-routed test project that links only the
Windows image decoder helper. It runs when the helper, its consumer/tests, pinned SDK or package
graph, and its CI routing/policy change. It does not build or test the full MAUI Windows app.
The isolated mise SDK does not install workloads, while the repository's `global.json` pins a
workload manifest version. This workload-free project passes `MSBuildEnableWorkloadResolver=false`
only to its locked restore and test commands so MSBuild does not fail while probing absent
workload manifests; the Windows target and WinRT decoder tests still compile and run.

The Windows language-model surface probe is a separate changed-file-routed test project. It
restores the same `Microsoft.WindowsAppSDK` 1.8.260710003 pin as the app, compiles projection
bindings for `GetUsablePromptLength`, `CreateContext`, `GenerateResponseAsync`, and
`LanguageModelOptions`, and reads the restored `Microsoft.WindowsAppSDK.AI` 1.8.79 WinMD. The
hosted job records prompt-length admission and the absence of an answer-token reservation member.
It does not call the model, implement the member MCP loop, or stand in for supported-device
generation. It uses the same workload-resolver opt-out as the decoder test.

Do not add `strategy.matrix.os` (or a second job that runs the same `dotnet test` / `swift test`
filter) unless the new OS compiles different source or links a different networking stack.

## Adding a test

1. Put it on Linux unless it needs Darwin, Security, SwiftUI, MAUI, or Xcode.
2. If it cannot run on Linux, wrap the test (or file) in `#if canImport(Darwin)` or
   `#if canImport(Security)` so Linux does not compile a skip-stub.
3. Collect coverage on the job that executes the compiled slice. Do not collect the same LCOV
   twice.
4. Advisory DTO fixture parity stays on the job that already builds that client test bundle
   (Linux .NET, macOS Swift).

See [CI runners](ci-runners.md) for the hosted label allowlist.

The Windows MAUI app compiles on `windows-latest` when .NET source, dependency or toolchain files change. This checks the actual `#if WINDOWS` and WinUI build graph; portable Core tests remain Linux-only. It uses committed Windows RID locks and the mise-managed SDK/workload set, with signing and packaging disabled. It runs on pull requests and merge groups only, never on a `main` push.

The Windows image preview, MAUI, and language-model surface routes share
`scripts/changed-file-route.mjs`. A pull request or `main` push routes on its verified
`base_sha..revision_sha` range; a merge group routes on `merge-base(origin/main, head)..head`, the
same whole-ref range as the docs-only route below. On every event, a diff that cannot be computed
(a missing base or a refused fetch) runs the Windows job instead of failing `verify`.

## Group routing

The contract and core jobs in the entry workflow (`produce`, `verify`, `dotnet-portable`,
`test-swift-core-linux`, `test-swift-core`, DTO parity) run on every non-docs change; they also
exercise `pnpm install` and `contracts:pull`. Each of the five platform callers has
`if: needs.verify.outputs.route-<group> == 'true'`, set by `verify` with
`scripts/native-group-routing.mjs` (same diff ranges, events, and fetch rules as the Windows routes
above). `swift-patch-coverage` runs only with `swift-ui`, because it needs the UI LCOV; Swift paths
outside `swift-clients/{core,ui,test-support,tooling}` and the app files the UI tests read have no
coverage obligation (`swift-clients/apps/**` is `patch_coverage_min: 0` in `.coverage-rules.yml`).

The first matching row owns a path; a changed path selects the union of its groups.

| Path pattern                                                                                                                                                                                                                                           | Groups selected                                         |
| ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ | ------------------------------------------------------- |
| `.github/actions/**`, `native-contract-tests.yml`, `contracts/**`, `.mise.toml`, `global.json`, `.nvmrc`                                                                                                                                               | all five                                                |
| Router, `changed-file-route.mjs`, `docs-only-routing.mjs`, and the scripts `prepare-native-contract` imports                                                                                                                                           | all five                                                |
| `.github/workflows/native-<group>.yml`                                                                                                                                                                                                                 | that group                                              |
| `swift-clients/tooling/turnstile-test-site-keys.txt` (also read by the MAUI app)                                                                                                                                                                       | the four Swift groups and `dotnet-apps`                 |
| `swift-clients/core/**`, `ui/**`, `test-support/**`, `tooling/**`, `dev/lib/toolchain-range.sh`                                                                                                                                                        | `swift-ui`, `swift-periphery`, `android`, `apple-apps`  |
| `swift-clients/apps/android/**`                                                                                                                                                                                                                        | `android`                                               |
| `swift-clients/apps/shared-app/**`, `shared-app-tests/**`, `shared-tests/**`, `iOS/**`, `macOS/**` (the UI tests read app sources, `project.yml`, `Info.plist` and `InfoPlist.strings`)                                                                | `swift-ui` (source tests read them), `apple-apps`       |
| `.coverage-rules.yml`, `scripts/swift-coverage.mjs`, `scripts/swift-ui-test-artifact.py`                                                                                                                                                               | `swift-ui`                                              |
| `scripts/verify-ios-test-tar.py`, `ios-launch-spawn-gate.py`, `resolve-swift-packages.sh`                                                                                                                                                              | `apple-apps`                                            |
| `scripts/test-plan-shadow*.mjs`                                                                                                                                                                                                                        | `swift-ui`, `dotnet-apps`                               |
| `dotnet-clients/tooling/select-xcode.sh`                                                                                                                                                                                                               | `swift-ui`, `swift-periphery`, `android`, `dotnet-apps` |
| `dotnet-clients/tooling/{harness,with-build-lock,resx-apostrophe-path}.sh`                                                                                                                                                                             | none (only `dotnet-portable` runs them)                 |
| other `dotnet-clients/**`, `.editorconfig`, `scripts/catalyst-*`, `scripts/windows-*-routing.mjs`                                                                                                                                                      | `dotnet-apps`                                           |
| `*.md`, `docs/**`, `tests/**`, `package.json`, `pnpm-lock.yaml`, `pnpm-workspace.yaml`, lint and agent config, non-native workflows, `dev/` setup and cleanup scripts, producer-only `scripts/` (`paired-*`, `repair-*`, `validate-dependabot-*`, ...) | none                                                    |
| Anything else                                                                                                                                                                                                                                          | all five                                                |

Fail-safe rules:

- A path that matches no row selects every group. Add a row only with evidence that no job of the
  skipped group reads the path (a `grep` of its workflow, the composite actions it uses, and the
  scripts they import); `tests/native-group-routing.test.mjs` checks the script rows against the
  scripts the native workflows reach and the cache-key paths each group hashes.
- A `main` push, an empty diff, and a diff that cannot be computed (a missing base, a refused
  fetch, malformed arguments) run every group.
- `Tests` accepts a skipped caller (and a skipped `swift-patch-coverage`) only when its route output
  is exactly `false`; a skipped job with route `true` or a missing route fails the gate. The
  docs-only branch is unchanged.
- Package manifests and lockfiles do not select a group: every job still runs `pnpm install
  --frozen-lockfile` through `prepare-native-contract`, no group job runs a pnpm script, and the
  entry jobs run `coverage:dotnet-core` and `coverage:swift`. `swift-patch-coverage` is the one pnpm
  script that skips with `swift-ui`, so a `coverage-check` bump is exercised by `coverage:dotnet-core`
  only.

## Docs-only changes

A pull request or merge group whose diff touches only `*.md` files or paths under `docs/` skips every
native build, test, and smoke job. `verify` computes a `docs-only` output with
`scripts/docs-only-routing.mjs`. A pull request routes on its verified `base_sha..revision_sha`
range. A merge group routes on `merge-base(origin/main, head)..head`, so an entry queued behind a
code entry still sees that code. `merge_group.base_sha..head_sha` is not used, because it is only
that entry's diff. The script fails safe to the full suite when the diff cannot be computed (a
failed fetch, a missing ref, no merge base). `produce`, `verify`, and the `Tests` aggregate still
run; `Tests` accepts skipped jobs only when `docs-only` is `true`. A main push never skips. No
native job reads Markdown or `docs/`, so keep it that way: a job that reads one must be excluded in
`isDocsOnly`. `validate.yml` is unchanged and always runs.
