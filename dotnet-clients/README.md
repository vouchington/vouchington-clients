# Voucha .NET Clients

This workspace contains the .NET client stack for Voucha. The product target is Windows desktop, and the MAUI app also ships a Mac Catalyst head so posts, referral links, topics, and auth flows can be exercised on macOS during development and CI.

## Current Status

- .NET SDK and workload set: the repository-root [`global.json`](../global.json) is the sole
  policy source; it pins SDK `10.0.401` and workload set `10.0.401` for the Xcode 26.6-compatible
  MAUI toolchain. `rollForward: latestFeature` lets a host use any later 10.0 SDK (`~10.0.401`,
  since the LTS is the 10.0 minor channel); setup and CI install the exact pin. A workload set
  installs only into its own SDK feature band, so where the harness resolves workloads (macOS and
  Windows, for MAUI) it also requires the `10.0.4xx` band of `workloadVersion`. Linux disables the
  workload resolver and accepts the whole range.
- Portable solution: `Voucha.DotNet.sln`.
- MAUI app targets: `net10.0-maccatalyst` and `net10.0-windows10.0.26100.0`.
- Rendered capability areas include authentication and account settings with household and
  payment-card management, news and sources, posts and compose, topics including native
  topic/source import and export plus signed-in top-hashtag recommendations and administrator
  mapping actions, profiles and friends, notifications, direct messages and support,
  lists, referral and landing pages, media playback, search, and role-gated staff operations. See
  [Native Client Strategy](https://github.com/vouchington/vouchington/blob/main/docs/overview/architecture/native-clients.md)
  for the rules and the [machine-readable evidence contract](https://github.com/vouchington/vouchington/blob/main/docs/requirements/client-feature-parity.json)
  for capability status. Track or report gaps in [client issues](https://github.com/vouchington/vouchington-clients/issues).
- API core: typed fixture-backed helpers plus Swift/web-route-parity endpoint factories under `src/Voucha.Client.Core/Api`.
- Auth core: cookie-backed session state, email OTP, MFA TOTP, dev-cookie injection, and a passkey assertion seam for platform implementations. Session renewal rotates both cookies through one shared operation and persists the server-provided lifetimes before releasing requests. Buffered JSON requests and bodyless GET exports may replay once after an exact `401 AUTH_REQUIRED`; auth routes and streaming uploads do not replay. Logout clears local credentials before its network request, and session generations fence delayed responses from earlier accounts. Product refresh flows use `CookieSessionStore`; low-level `RefreshSession` requests retain their explicit body and fenced `Set-Cookie` persistence without entering automatic recovery.
- Deep linking: `voucha` protocol activation on Windows and Mac Catalyst, with MAUI lifecycle hooks and an app-shell coordinator that selects existing native targets or opens Session for login links.
- Post compose: native signed-in post/community-post creation for discussions, reviews, data points, links, articles, and blogs. CAPTCHA-gated submissions open the shared MAUI Turnstile challenge and send the resulting token; local development can opt into omitting it with `VOUCHA_POST_COMPOSE_CAPTCHA_BYPASS=true`, which only succeeds against backends already configured with `SKIP_CAPTCHA_VERIFICATION=true`.
- CI: portable restore/build/test plus Core changed-line coverage at 80% on Linux, rendered
  MAUI page tests plus a Mac Catalyst smoke build on macOS, and Windows image decoder tests
  (path-routed before merge, always run on a `main` push). Do not run `Voucha.DotNet.sln` on macOS.
  App coverage is explicitly exempt because the platform app shell is not instrumentable by
  Coverlet. See [native CI test placement](../docs/development/native-ci-test-placement.md).
- Local models: Windows uses the Windows system language model through the Windows App SDK, while
  both heads support UUID-scoped OpenAI-compatible endpoint profiles. Windows model setup is an
  explicit user action, and local failures restore the draft without automatic fallback.

## Local checks

Run the local .NET harness through mise from the repository root. It accepts any SDK in the root
`global.json` range (see [toolchain-range.sh](../dev/lib/toolchain-range.sh)) and keeps the installed SDK separate from Homebrew or other host installations:

```sh
mise install
mise exec -- ./dotnet-clients/tooling/harness.sh
```

For individual checks, run from the repository root:

```sh
mise exec -- ./dotnet-clients/tooling/harness.sh --checks build
mise exec -- dotnet test dotnet-clients/Voucha.DotNet.sln --configuration Release --no-build
mise exec -- dotnet format dotnet-clients/Voucha.DotNet.sln --verify-no-changes --no-restore
mise exec -- ./dotnet-clients/tooling/with-build-lock.sh dotnet build dotnet-clients/src/Voucha.Client.App/Voucha.Client.App.csproj --configuration Release --framework net10.0-maccatalyst --no-restore
mise exec -- ./dotnet-clients/tooling/harness.sh --checks ast-grep
mise exec -- ./dotnet-clients/tooling/harness.sh --checks resx-path
```

The harness restores the portable solution in locked mode, verifies formatting, runs the ast-grep
presentation and Core-boundary scans, proves generated RESX satellite resources still load when the
MSBuild artifacts path contains an apostrophe, and builds in Release. Selecting `--checks fmt` or
`--checks build` restores once in locked mode, even when you select both. If restore fails, the
harness skips formatting, the build and its NsDepCop probe and reports the restore diagnostics.
It ignores an ambient `ArtifactsPath` so concurrent worktrees keep build outputs isolated,
including when the checkout
path contains spaces or apostrophes. Full portable tests, rendered MAUI page tests, and MAUI smoke
builds remain in CI. The rendered page tests require the pinned MAUI workload, run separately from
the portable solution, and do not require the exact Xcode version used by the Mac Catalyst smoke
build.

Core and App builds run NsDepCop to keep HTTP request types in the API and MCP transport
namespaces. The file-specific exceptions in [.editorconfig](.editorconfig) explain where
platform wiring or transport code needs them. Core checks HTTP child namespaces with
[CoreHttpChildAnalyzer](tooling/CoreHttpChildAnalyzer.cs) because NsDepCop gives a wildcard
denial priority over the Api and Agent exceptions. The build harness checks both policies. Run
`mise exec -- ./dotnet-clients/tooling/harness.sh --exec bash tooling/fixtures/nsdepcop/check.sh`
after restore to check the fixture separately.

ReferenceTrimmer checks those two projects'
dependency declarations. The repository's ast-grep scan checks explicit `ApiRequest` construction
and target-typed variable initializers, including same-file aliases. It also checks API path
literals and fixture declarations in production source.

Before `--exec` and any selected restore, format, RESX-path, or build check, the harness selects
the repository-pinned .NET SDK with `mise where dotnet` and `mise which dotnet`. It requires an
installed executable inside that mise installation root, checks its version against `global.json`,
and then uses the selected absolute host for commands. It exports that installation root as
`DOTNET_ROOT` and places it first on `PATH` for child scripts. Missing or mismatched SDKs stop the
check before a build lock or .NET command starts; the harness does not install SDKs or fall back to
an unrelated host on `PATH`.

The repo-local mise environment avoids choosing an unrelated Homebrew or user-local SDK. Run
`mise install` after changing toolchain pins, then use `mise exec --` for direct .NET commands. An
ast-grep-only run remains SDK-independent. The external
RESX fixture receives a runtime copy of the root policy so its temporary project cannot escape SDK
selection.

## Dependency-aware test planning

For ordinary source edits, batch compatible changed files with `no-mistakes`. For a dependency
manifest or lock change, compare the semantic base and head revisions:

```sh
pnpm exec no-mistakes tests plan dotnet --base origin/main --head HEAD --format json
```

The planner traces `Directory.Packages.props`, project `PackageReference` and `ProjectReference`
edges across Core, App, Core.Tests, and App.Tests, plus all nine committed generic,
framework-only Mac Catalyst, and Mac Catalyst RID-specific package locks.
Inspect causal `reasons` separately from the `sample` group. If JSON reports a missing baseline or
unsupported MSBuild/dependency form, follow the configured conservative policy rather than treating
an empty causal group as proof that no tests are affected. App.Tests is outside
`Voucha.DotNet.sln`; run any emitted App test command explicitly, or reproduce it with:

```sh
dotnet restore dotnet-clients/tests/Voucha.Client.App.Tests/Voucha.Client.App.Tests.csproj --locked-mode
./dotnet-clients/tooling/with-build-lock.sh dotnet test dotnet-clients/tests/Voucha.Client.App.Tests/Voucha.Client.App.Tests.csproj --configuration Release --no-restore
```

PRs and merge groups use uncapped CI plans for portable Core on Linux and MAUI App on macOS.
An empty or uncertain plan runs the full suite. Pushes to `main` run both suites in full.
The macOS job builds and tests `Voucha.Client.App.Tests` separately and verifies the native lock inventory.

CI collects LCOV from the portable Core test suite and runs the no-mistakes `coverage-patch` rule,
configured in `scripts/coverage-patch-config.mjs`: 80% of changed Core lines, failing a missing or
empty report. The rendered App test project remains a documented exemption: MAUI's platform shell is
compiled and smoke-tested on Mac Catalyst, but Coverlet cannot instrument it reliably. Use
`COVERAGE_BASE=origin/main COVERAGE_HEAD=HEAD pnpm run coverage:dotnet-core` after producing
`dotnet-clients/TestResults/core/lcov.info`. Before pushing, run `pnpm run coverage:dotnet-core:local`
instead: it uses the same rules and report path but only advises, so it reports a shortfall without
blocking and skips cleanly if you have not produced `lcov.info` yet; it is early insight, not the
gate. Use `pnpm run test:plan:dotnet --base origin/main --head HEAD` first to get the affected test
commands to run. A `no LCOV record for this changed file` finding means the report does not cover
that file, not that it is covered: check the report path and that the run compiles the file.
Local compiler-capable commands may use `with-build-lock.sh`; it waits up to 60 seconds and fails
closed. GitHub Actions does not wrap those commands. `dotnet test --no-build` remains outside that
lock.

NuGet restores use nuget.org as the only package source. The SDK's local `library-packs` and
fallback folders are disabled because different .NET distributions can contain packages with the
same version but different content hashes. Local and CI runs reuse per-user package, HTTP, and
plugin caches under `${XDG_CACHE_HOME:-$HOME/.cache}/voucha/dotnet` (override with
`VOUCHA_DOTNET_CACHE_ROOT`). Per-run scratch state stays under `VOUCHA_DOTNET_TEMP_ROOT`, and the
harness environment replaces inherited NuGet/MSBuild routing so hostile host paths cannot leak
into the build.

The harness suppresses successful check output and replays complete failed-check output. It then
ends failures with an execution-ordered `failed checks:` table containing each check name,
classification, original exit status, integer elapsed seconds, and its final 40 combined-output
lines. `host-timeout` and `lock-timeout` require exact `expensive-build` or
`host-package-manager` wrapper markers with their matching exit statuses; generic host-pressure
diagnostics remain `check-failure`. See
[Host Locks](../docs/development/host-locks.md#native-harness-timeout-classification).

When changing a MAUI dependency, regenerate the framework-only Core Mac Catalyst lock and both app and Core locks for `maccatalyst-arm64` and `maccatalyst-x64`. Use the matrix helper below so every restore receives the correct `TargetFramework` and `RuntimeIdentifier` properties. Regenerate from an empty `NUGET_PACKAGES` and `NUGET_HTTP_CACHE_PATH`, then repeat every restore with `--locked-mode` and confirm the lockfiles remain unchanged. SDK and workload updates must change both pins in the repository-root `global.json` together before regenerating the locks.

Follow the repository [frozen-install policy](../docs/development/reference-dependency-updates-frozen-install-policy.md#nuget)
for dependency review and audit evidence. For the complete twelve-lock matrix, use
`bash dotnet-clients/tooling/restore-locks.sh update` followed by
`bash dotnet-clients/tooling/restore-locks.sh verify` with isolated `NUGET_PACKAGES` and
`NUGET_HTTP_CACHE_PATH`, `NUGET_PLUGINS_CACHE_PATH`, and `NUGET_SCRATCH`, while keeping lock-restore
MSBuild artifacts in an isolated checkout-local tree. Dependabot uses that trusted macOS path only for literal central package
versions; SDK/workload and `MauiVersion` updates remain manual, and repaired NuGet PRs require
manual merge.
The restore helper partitions that artifact tree into portable, app-test, and per-RID graphs so a
later restore cannot overwrite the assets consumed by a subsequent `--no-restore` build.
Unlike ordinary development, this lock boundary uses a fresh job-scoped SDK root and requires the
exact `sdk.version` declared in the repository-root `global.json`; this prevents `latestFeature` from selecting a newer SDK
left by an earlier job on a persistent runner.

Windows packaging can be built locally on Windows. CI compiles the actual Windows MAUI app on `windows-latest` without packaging or signing. The same runner compiles and reads the pinned Windows App SDK 1.8 language-model WinMD. Both are path-routed before merge and always run on a `main` push. That probe does not generate text. Mac Catalyst remains the rendered App test host.

## Structure

- `src/Voucha.Client.Core/` contains portable models, API services, auth/session services, and view models.
- `src/Voucha.Client.App/` contains the thin .NET MAUI shell for Mac Catalyst and Windows. It is
  built separately from the portable solution after installing the MAUI workload.
- `tests/Voucha.Client.Core.Tests/` covers portable client behavior.
- `tests/Voucha.Client.App.Tests/` covers rendered MAUI page behavior and is intentionally excluded from the portable solution because it requires the MAUI workload.
- `FeatureFlagOverridesViewModel` owns device-local override reads, administrator/developer access,
  persistence, and immediate effective-state publication. Its local mutations never call Dynamic
  Config endpoints or open a web surface. `FeatureFlagOverridesPage` is a standalone native entry
  from the role-aware Engineering hub, separate from `DynamicConfigPage`.

## Configuration

Release builds default to `https://voucha.ai`. Set `VOUCHA_API_BASE_URL` and `VOUCHA_WEB_BASE_URL`
for local development. `VOUCHA_TURNSTILE_SITE_KEY` overrides
`NEXT_PUBLIC_CLOUDFLARE_TURNSTILE_SITE_KEY`, which overrides packaged assembly metadata.

Debug and other non-Release builds use Cloudflare's always-pass visible test site key
`1x00000000000000000000AA` when those inputs are absent. The widget then returns Cloudflare's
dummy token `XXXX.DUMMY.TOKEN.XXXX`. That token verifies only against a server configured with
Cloudflare's matching Turnstile test secret. Production secrets reject it, so a Debug app works
with a local or staging server that uses the test secret and does not verify against production.

The MAUI project embeds the public `VouchaApiBaseUrl` and `VouchaTurnstileSiteKey` MSBuild
properties as assembly metadata. `TurnstileSiteKey.targets` accepts `VOUCHA_TURNSTILE_SITE_KEY`
and the producer's public `NEXT_PUBLIC_CLOUDFLARE_TURNSTILE_SITE_KEY`. A Release build fails when
the resolved key is empty or is a Cloudflare test site or secret key. Runtime environment values
override the packaged values. Pass an explicit non-test public site key with
`-p:VouchaTurnstileSiteKey` for a Release build; a development machine's runtime environment does
not configure an installed app. The Release runtime also rejects a missing or test key. The
production site key stays outside this repository, and this does not introduce a packaging or
signing pipeline.

`TurnstileReleaseMetadataTests` imports the MAUI project's metadata declarations into a
portable test executable, builds it in Debug and Release, then calls `AppConfig.FromAssembly`
with no runtime overrides. It uses a synthetic API host and example Release key. The release
owner still needs to verify the approved inputs against the Windows app itself.

`VOUCHA_SENTRY_DSN` overrides the packaged `VouchaSentryDsn` assembly metadata. Both Debug and
Release leave that value empty, and an empty value does not start Sentry, does not fail the
Release build, and does not send events. A configured DSN reports crashes and performance with
the opaque account id only. Release/environment overrides and trusted debug-symbol upload are
described in [Native Sentry releases](../docs/development/native-sentry-releases.md).

## Agent rules

Read [AGENTS.md](AGENTS.md) before implementation for native parity, portable-core boundaries,
session storage, TLS pinning, and file-size invariants.

## Windows passkey sign-in

The existing Session passkey action uses the Windows WebAuthn system dialog, including Windows
Hello and supported external authenticators. It requires a Windows release exposing WebAuthn API
version 1 or later. The app forwards the server user-verification requirement, supplies a 60-second timeout, forwards
cancellation to Windows, and sends an assertion (`authenticatorData`, `clientDataJSON`, `signature`,
and `userHandle`) to the existing authentication verification endpoint. The configured HTTPS web
origin must exactly match the server's relying-party ID; the release defaults use `voucha.ai`.

When sign-in requires a second step, the Windows action requests options for the active login
attempt and submits the assertion to `/api/v1/auth/mfa/passkeys/authentication/verification`.
Unsupported devices keep the authenticator code option. Leaving before submission cancels the
prompt. After submission, the client finishes checking the refreshed account even if the page closes.

Device validation requires Windows with a passkey registered for that relying party. Open Session,
select passkey sign-in, and complete the OS dialog with Hello or an available security key. Check
that the authenticated session appears. Repeat with dialog cancellation, an unavailable credential,
and an expired challenge; each must leave the user signed out and allow another attempt. A canceled
application operation must dismiss the OS dialog without submitting an assertion. Fake-API tests
cover request buffers, cancellation, native errors, and cleanup; they do not establish that a physical
authenticator completed sign-in. Mac Catalyst retains its AuthenticationServices implementation.

The Win32 declarations follow Microsoft's [WebAuthn header](https://github.com/microsoft/webauthn/blob/master/webauthn.h)
and [assertion options documentation](https://learn.microsoft.com/windows/win32/api/webauthn/ns-webauthn-webauthn_authenticator_get_assertion_options).
