# GitHub-hosted CI runner policy

This repository uses GitHub-hosted ephemeral runners. Every workflow job must select a label from
the closed allowlist:

- `ubuntu-slim` is the default for credential-free Linux checks, workflow routers, aggregators, and
  API-only jobs.
- `ubuntu-latest` is used for Linux work that needs Docker, a tool container, or a full GitHub
  Ubuntu image.
- `macos-latest` is used for macOS native build, test, and dead-code checks.
- `windows-latest` runs .NET `BitmapDecoder` tests, the pinned Windows App SDK language-model
  surface probe, and the actual Windows MAUI app compile check: path-routed on pull requests and
  merge groups, and always on a `main` push. These exercise
  Windows-only source and WinUI. The surface probe reads restored package metadata and compiles the
  projected admission APIs. It does not generate with the language model.

Which native tests belong on each label, and when a second OS is forbidden, is documented in
[native CI test placement](native-ci-test-placement.md).

Public repositories automatically receive the public allocation for these labels: Linux
`ubuntu-latest` has four vCPUs and 16 GB RAM, while `ubuntu-slim` remains single-CPU. Keep compiler
parallelism adaptive to the host. Linux ARM migration requires measured benefit and native-tool
compatibility; the current Android NDK compiler is x86_64-only. `macos-latest` already uses ARM.

The MAUI Mac Catalyst smoke build is required. Its Xcode selector resolves the macOS SDK with
`xcrun`, checks the SDK's Mac Catalyst support and asset compiler, and fails if the pinned workload's
required Xcode version is unavailable. A missing toolchain must not turn an unrun app build green. The Mac Catalyst GUI preflight is a
separate required job. It does not add steps to the MAUI smoke job.

Do not add `self-hosted`, other `windows-*`, or unlisted `ubuntu-*` / `macos-*` labels. The three
Windows jobs are routed by changed paths before merge and always run on pushes to `main`.
Windows app packaging and signing remain out of scope.

Hosted VMs are single-job and discarded after the run. Jobs check out the revision they execute and
must not run persistent-workspace cleanup, restore a trusted base only to wipe the disk, or isolate
`$HOME` against a shared persistent host.

Jobs may restore hash-keyed GitHub Actions caches for package stores and checksum-verified download
archives. Frozen install commands remain the authority (`--frozen-lockfile`, `--locked-mode`,
`--force-resolved-versions`). Extracted toolchains, SDKs, and NDK trees stay in `$RUNNER_TEMP` and
are not cached, except for the Ubuntu `android-runtime-sdk` cache: downloading the Android
emulator and API 35 Google APIs system image from Google on every run failed on a truncated
archive and ejected an unrelated pull request from the merge queue (#1377). Every cache restores on every run, with `continue-on-error`, so a failed restore is
a miss, and workflow restore steps set `timeout-minutes` so a hung restore cannot hold the job. A
missing primary key is saved only from `refs/heads/main` (a push, or a manual run on main), with
`actions/cache/save`; no job uses the combined `actions/cache` step, which also saves on pull-request
refs. An entry saved from a pull request is scoped to that ref, nobody else reuses it, and it still
counts against the repository's shared 10 GB budget, where it can evict main's entries. Pull
requests and merge-queue runs restore and install, and they do not save. Another job may reserve
that key first; the lost save does not fail the run. `tests/ci-cache-policy.test.mjs` checks these
rules for every workflow and composite action.

The pnpm stores set no `restore-keys`: a fallback store carries older lockfiles' packages into each
save, so the store only grows. Callers of `resolve-swift-packages` for one platform pass the same
`clones-dir`, because `actions/cache` versions an entry by its path. Keep each entry at or under
1 GB and the total under about half the budget, except for `android-runtime-sdk` (the API 35
Google APIs system image alone exceeds 1 GB, and caching the verified installation avoids
repeated Google downloads that eject pull requests from the merge queue, #1377); read current
entries and sizes with
`gh cache list --repo vouchington/vouchington-clients --sort size_in_bytes`.

The Windows image decoder NuGet cache keeps the main-only save policy, after the job's tests succeed.
Its exact key, package paths, and workload-specific restore prefix stay the same. A PR with new
dependencies may restore a main prefix and download the missing packages, but it does not save a
branch-local cache copy. This reduces competing cache writes; it does not guarantee that a cache
remains available or that a job gets faster.

## Merge queue and main pushes

The required checks `validate` (`validate.yml`) and `Tests` (`native-contract-tests.yml`) run on
`pull_request` and on `merge_group` (`checks_requested`). The default-branch ruleset requires the
merge queue (squash), so the required checks run against the exact combined result of the queued
pull requests on top of `main`. Two pull requests that each pass alone can still conflict
semantically, as a duplicate Swift declaration once did; the queue catches that before it lands
(#705). A `merge_group` run checks out `github.sha` (the queue commit, equal to
`merge_group.head_sha`), uses `merge_group.base_sha` where a pull request uses its base SHA, and has
no `pull_request` or `before` payload.

`native-contract-tests.yml` calls the platform groups as reusable workflows: `native-swift-ui.yml`,
`native-swift-periphery.yml`, `native-android.yml`, `native-apple-apps.yml`, and
`native-dotnet-apps.yml`. Each caller runs only when `verify` routes its group (see
[group routing](native-ci-test-placement.md#group-routing)); a `main` push routes every group. The
`Tests` gate requires each caller job to succeed, or to be skipped with its route `false`; the .NET
group ends in a gate job that keeps the route-gated skip rules for its MAUI and Windows jobs.

A push to `main` runs the full native suites, including Windows and Release Catalyst, and keeps
cache saves and symbol uploads. A cache hit cannot skip a test. The workflow concurrency group
uses the PR number or ref. Only pull requests cancel in progress. Main has one active run and
one pending slot. A newer push can replace the pending run, so investigate the range since
the last green main run.

If the aggregate or DTO check fails on main, a separate job with Issues write permission comments
on the open GitHub Actions regression report or opens one if none matches. Each report links to
the failing run attempt. Check for an omitted class, reproduce against the verified range and add
a regression test for any confirmed selection gap. The job skips checkout and fetches only
`scripts/report-main-failure.mjs`. It verifies the file against the workflow’s pinned SHA-256
before execution. When changing the script, update `REPORTER_SHA256` in the workflow.
See [native test selection](native-ci-test-placement-routing.md#native-test-selection).

## mise binary cache

`jdx/mise-action` runs only in `.github/actions/setup-mise` and in the `setup-mise-toolchain` and `setup-swift-native` composites, which carry the same steps inline (a composite's `./` path resolves against `GITHUB_WORKSPACE`, so it cannot call a sibling from the `trusted-clients` checkout; a test pins the three copies together). A job that downloaded the
mise binary from a github.com release asset failed on a 403 or a curl exit 56 and ejected an unrelated
pull request from the merge queue (issue #766), and with `cache: false` mise-action never caches the
binary. The action pins one mise release (its `version` input, so the cache key is stable), restores
`bin/mise`, `bin/mise-version` and the signed `SHASUMS256-<version>.txt` files with `actions/cache`, and
only then runs mise-action. mise-action finds the binary, checks it against the cached signed checksums
without the network, and skips the download. Only a `push` to `main` saves the cache, keyed on the mise
version, `runner.os` and `runner.arch`; pull requests and merge groups restore only. Tool installs stay
uncached (`cache: false`). To bump mise, change the version in all three. The first `main` push per
runner OS and architecture refills the cache. Until then a key miss downloads as before. There are
no retries.

## pnpm

pnpm is not pinned. No `package.json` declares `packageManager`, `devEngines.packageManager`, or
`engines.pnpm`. Under such a pin, pnpm 12 writes `pnpm-lock.yaml` as two YAML documents, and
single-document readers such as Dependabot
([dependabot/dependabot-core#15904](https://github.com/dependabot/dependabot-core/issues/15904))
misread it. Unpinned, the lockfile stays one document.

- Locally, install any pnpm 12 release and run `pnpm` from `PATH`.
- In CI, every job or composite action that runs pnpm adds `pnpm/action-setup` directly after
  `actions/setup-node`. Its only input is `version: latest-12`, so the action runs
  `pnpm self-update latest-12` and CI uses the newest mature pnpm 12 release. `self-update` ignores
  `pnpm-workspace.yaml`, so each setup step also sets `PNPM_CONFIG_MINIMUM_RELEASE_AGE` to the
  workspace `minimumReleaseAge` (7 days); without it pnpm's one-day default applies. When the
  newest 12.x release is younger than that, `self-update` installs the newest mature one instead.
  New 12.x releases reach CI without a pull request; moving to pnpm 13 needs one.
- Do not pass a bare `version: 12`. That range matches the pnpm the action bundles (12.3.4 in
  v6.1.0), so the action skips `self-update` and keeps it. pnpm 12.3.0 through 12.4.2 make
  `pnpm dlx` exit 1 with `ERR_PNPM_IGNORED_BUILDS` for packages with build scripts, such as
  `wrangler`; 12.5.0 fixed it.
- Workflows, scripts, and the native lock wrappers run `pnpm` from `PATH`. Nothing bootstraps pnpm
  through Corepack or a versioned `npx pnpm@<version>` call.
- Dependabot runs the pnpm bundled with its updater image.

[`tests/pnpm-setup.test.mjs`](../../tests/pnpm-setup.test.mjs) enforces these rules, including one
action release and one `latest-<major>` across every call site. To change the major, update every
`pnpm/action-setup` call in the same change.

### Release age

Automated updates wait 7 days before adoption: pnpm installs and every Dependabot ecosystem. First-party packages and dated security-fix exemptions skip the wait. Exact pins (mise tools, the .NET SDK and workload, Swift and Xcode) change only in a reviewed pull request and have no age gate of their own.

| Source                                         | Gate                                                                                                                                                              |
| ---------------------------------------------- | ----------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| pnpm installs                                  | `minimumReleaseAge: 10080` in `pnpm-workspace.yaml`; first-party packages, and exact security-fix versions with a removal date, are in `minimumReleaseAgeExclude` |
| CI `pnpm self-update`                          | `PNPM_CONFIG_MINIMUM_RELEASE_AGE: '10080'` on every `pnpm/action-setup` step                                                                                      |
| Dependabot npm, actions, NuGet, SwiftPM        | `cooldown.default-days: 7` on every entry; npm excludes its first-party packages. The other ecosystems have none to exclude                                       |
| NuGet, SwiftPM, GitHub Actions `uses:` pins    | No install-time age gate exists; the pinned manifest plus Dependabot cooldown is the gate                                                                         |
| mise tools, .NET SDK and workload, Xcode, curl | Pinned to exact versions; they change only through a reviewed pull request                                                                                        |

[`tests/release-age-policy.test.mjs`](../../tests/release-age-policy.test.mjs) and
[`tests/pnpm-setup.test.mjs`](../../tests/pnpm-setup.test.mjs) enforce the pnpm and
Dependabot values. Dependabot security updates are not delayed by the cooldown.

## Android validation

Swift Android native compilation and APK assembly run in one macOS job that executes
`pre-push.sh --phase app`: a single Gradle invocation builds the native Swift product, the Kotlin
libraries and both APKs, with Gradle parallelism enabled. Host Swift package tests and native
test-library preparation run in parallel jobs. The job still verifies the exact native contract
but omits candidate pnpm installation; its candidate tooling uses Node builtins, shell, Swift, and
Gradle. The job uses the runner image's Android SDK:
[`verify-android-sdk`](../../.github/actions/verify-android-sdk/action.yml) checks offline that the
needed packages are preinstalled, installs none, and fails naming a missing one. The
`native-android-build` job in `paired-native-contract-attestation.yml` uses the same action. The
Swift toolchain, Swift Android SDK, and NDK are still materialized in the job. The existing
cookie runtime job also reports the stable `Swift Android Skip` check: it first requires the app
job, host tests, and test libraries to succeed, then runs the full cookie restart proof. `Tests`
requires the Android reusable workflow to succeed. The job budget is 35 minutes, a safety bound and not evidence
that the under-ten-minute target has been met.

On Ubuntu the cookie test uses the
[`android-runtime-sdk`](../../.github/actions/android-runtime-sdk/action.yml) cache. Its key covers
the OS, architecture, package list, command-line tools version and verification script. A miss runs
`setup-android`. Only a push to main saves the verified installation, before any AVD or test run.
A hit checks file digests and lists installed packages offline. The manual paired workflow remains isolated
from dependency caches and continues to install its own SDK and pinned emulator.

If a bad entry fails verification, evict its exact key or update the action to rotate the key.

The dedicated host job runs the planner-selected source tests with
`run-android-host-swift-tests.sh --package-path swift-clients/apps/android --filter
VouchaAndroidTests` on Xcode 26.6 with Swift 6.3.3. Swift 6.4 remains on the Android Gradle
path, and the later emulator instrumentation uses the exact candidate APKs. The Gradle build
records a pinned `--profile` summary.
Reported task and category durations may overlap and are not a critical-path sum.

The Ubuntu test-library job shares the Linux SDK and NDK download key with `build-android-core`,
which warms it on main. The pinned Swift container resolves the frozen Android package and runs
the same test-library phase. The job runs on main even on a cache hit.

The macOS Android archive and Gradle caches restore by pinned input keys on every run. Gradle's
task-output build cache is separate from its user home: local builds use the canonical Darwin
temporary directory, while GitHub Actions uses a private stable runner-home path because cache
archives retain absolute paths across hosts. The app job restores the task-output cache. Test-library validation uses SwiftPM without Gradle, so it does not download
that cache. The app job uses the same checked task-output path that `pre-push.sh` gives Gradle. Only a `main` push writes a missing key:
the app job saves the macOS checksummed downloads after SDK materialization,
and the app job saves its Gradle user home and task-output snapshot after APK upload. The
task-output save accepts at most 512 MiB of logical regular-file bytes, 100,000 members, and a
30-second scan; an oversized cache simply stays job-scoped. Full app tasks and candidate APK
checks remain required on hits.
Pull requests still compile from source on a miss, but do not write large per-PR cache copies
that compete with the default-branch entries. The archive key follows the checksum-bearing
materialization script, so an unrelated workflow edit does not invalidate verified downloads.
The task-output key partitions runner OS, architecture, canonical cache path, pinned Swift/Skip/
Gradle configuration, Android input hash, and snapshot kind (`app`). All runs try the exact input
hash before falling back to a compatible snapshot for the same OS, architecture, path, and
configuration. An exact hit skips only the task-output save. The app job still builds and uploads
both APKs for runtime proof. If the entry is evicted, the next successful `main` build can save it
again. Gradle still fingerprints task inputs and executes missing work. Pull
requests never publish persistent snapshots.

A missing compatible cache or changed configuration still requires a cold build. The single app
job has a 35-minute budget; native performance and warm-cache timing still require hosted-run
validation.

The cookie restart runner bounds emulator shutdown after the instrumentation phases. It stops
and reaps only its captured emulator child, including a child that ignores termination or is
stopped. Cleanup preserves an earlier test failure and fails an otherwise successful run if the
owned emulator cannot be stopped. Host regression tests cover shutdown behavior; they do not
replace emulator instrumentation.

The app build uses pinned Gradle's local `--profile` report. CI writes its configuration,
dependency, and task durations, plus bounded generated-state size measurements, to the existing
job summary and log. Task durations can overlap and do not represent critical-path wall time.
The report is diagnostic only: the same app and instrumentation tasks remain required, and a
profiling-summary error cannot turn a failed build green. Generated build trees and extracted
toolchains remain job-scoped; the summary does not publish or cache them.

## Event-driven orchestration

Workflow dependencies must use GitHub events, job dependencies, or exact completion reports. Do
not keep a runner alive to poll pull requests, checks, or other workflow runs. Bounded retries for
transient API failures and short failure-diagnostic collection windows are not orchestration
polling and remain permitted.

## Dependabot native repair

`repair-dependabot-dotnet-locks.yml` regenerates the .NET restore matrix's twelve lockfiles, while
`dependabot-swift-android-repair.yml` repairs Android Skip's checked archive version and checksum,
and syncs a core Swift bump into the downstream locks.
No workflow arms auto-merge; Dependabot PRs merge through the ordinary triage path. At cutover,
auto-merge was disabled on the one open Dependabot PR that the removed workflow had armed (#696),
so no earlier arming bypasses triage. Both
workflows run on `pull_request` (the org dropped `pull_request_target`). Their jobs run only when
`github.actor` and the PR author are `dependabot[bot]` and the head branch lives in this
repository; fork pull requests never reach a job, let alone a write path. Jobs still check out
only the exact live default-branch base SHA (`persist-credentials: false`) and fetch candidate
dependency files as inert API data, so repair scripts and `pnpm install` never execute the
Dependabot head tree.

Trust model under `pull_request`: the workflow definition itself comes from the pull request's
merge ref, not from the default branch, so the base-SHA checkout protects the scripts but not the
workflow YAML or its `uses:` refs. To close that, repair never runs when a PR changes anything
under `.github/` (including a rename away from it). An early job that holds no secret and runs no
action (`gate` in the .NET workflow, the `Capture live Dependabot identity` step of `prepare` in
the Swift workflow) lists the PR's changed files through the API, fails closed on an API error or
a truncated listing, and sets `eligible=false` if any path starts with `.github/`. Every
downstream job, including the one whose step receives `CI_PUSH_TOKEN`, requires that
output. The gate is a job-level check, not `paths-ignore` or a negated `paths:` pattern: a negated
pattern still triggers when another changed file matches, and `paths` cannot be combined with
`paths-ignore`. A `github-actions` Dependabot bump therefore never reaches a write path, and the
ecosystem checks (`nuget` for .NET, the Skip classifier for Swift) independently reject it.
Because `.github/` is unchanged, the merge-ref workflow and local composite actions equal the
base's, and every `uses:` in the write-capable jobs is pinned to a full commit SHA (asserted by
tests). The remaining trust is in the actor, author, same-repo, branch, and `web-flow`-verified
head gates, the exact-diff and path allowlists, and the head lease. GITHUB_TOKEN is read-only in
every job (`contents: read`, `pull-requests: read`, `actions: read`); it never pushes.

Dependabot-triggered `pull_request` runs read only Dependabot secrets, not Actions secrets.
`CI_PUSH_TOKEN` must therefore exist as an organization Dependabot secret with access to this
repository; the organization Actions secret of the same name is not read here. It is the only secret
either workflow reads. Pushes made with the default GITHUB_TOKEN do not trigger
workflow runs, so both publishers use `CI_PUSH_TOKEN` to trigger CI on the repaired head.

The Swift Android repair workflow first checks the exact live head's API identity and
verification status.
Only a verified Dependabot-authored head committed by GitHub's `web-flow` identity proceeds to the
existing metadata signature verification.
Human-authored or unsigned repair commits use the ordinary reviewed PR path; they do not enable
trusted repair. API failures and malformed or mismatched commit responses still fail
closed. Substantive native validation remains separate from this eligibility decision.

After the initial live PR identity is verified, the prepare job records its exact base and head and
defaults eligibility to false before looking up commit verification. If that later lookup fails,
the prepare job fails and its downstream repair job remains blocked.

Read-only publishers revalidate the live Dependabot identity, base and head SHAs, raw Git change
types, candidate and artifact allowlists, artifact provenance, hashes, and the head lease. They
build repair trees with temporary Git indexes; only the final write step receives `CI_PUSH_TOKEN`.
Both publishers send the validated tree
through GraphQL `createCommitOnBranch`, with `expectedHeadOid` as the head lease, so GitHub signs
the commit. The API authors it as the token's owner, not Dependabot: the merge policy then sees two
authors. Its `[dependabot skip]` line still lets Dependabot rebase over it. Each repair is one write
that needs only Contents write on this repository; neither publisher opens, edits, or labels a pull
request, or changes `.github/`.

A core repair (`repair-kind=swift-core`) copies the revision and version of each package that the UI
or Android lock pins at the same location as core, leaving `originHash` and every other pin alone,
and updates the Apple privacy inventory rows and manifest links. It fails, leaving the pull request
to a person, when core adds, removes, or moves a package, a version tag does not resolve to the
pinned revision, or an upstream `PrivacyInfo.xcprivacy` differs between the two revisions. It does
not review the inventory's prose about which products ship or link a package. See
[Frozen-install policy](reference-dependency-updates-frozen-install-policy.md) for the authoritative
manifests and generated-output sets.
