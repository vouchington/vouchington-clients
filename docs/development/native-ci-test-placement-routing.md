# Native Ci Test Placement Routing

The `Tests` gate follows the reusable workflows across runner changes. The Linux import check
and macOS production scan remain in `swift-periphery`. In `android`, the Linux test-library
build and the macOS host tests and app build must all pass before the cookie proof can succeed.
The existing route outputs still control when either group can be skipped.

## Native test selection

On PRs and merge groups, `.github/actions/native-test-plan` runs the pinned
`no-mistakes tests plan swift` or `dotnet` in the prepared candidate. It uses the same planner
as `pnpm run test:plan:swift` and `test:plan:dotnet`, requesting scoped JSON instead of commands.
The `ci` environment selects direct and dependent tests without the local pre-push limits
or sampling. The range starts at the verified PR base or `merge_group.base_sha` and ends at the tested merge
revision. When earlier queued entries separate that base from the common ancestor with
`origin/main`, the job also plans the entire combination and unions the selections. A fallback
in either range runs the full suite. Main skips planning and runs every suite.

The planner can emit a package or project command for a small file selection.
`scripts/native-test-plan.mjs` reads the selected files to build XCTest class filters for
Swift core (Linux and macOS) and UI, and VSTest filters for portable Core and MAUI Release and
Debug. Test support, DTO parity and dedicated Debug fixture checks stay separate. Failed,
empty, oversized, warned or ambiguous plans run the full suite. Configured full-suite triggers
include `contracts/**`, Swift manifests and .NET project inputs. Simulator launches, macOS smoke, Catalyst GUI and builds, Android,
Windows and Periphery keep path routing. A unit-test class filter cannot select their work.

The `coverage-patch` gate still consumes the selected run's LCOV with the same patch thresholds and artifact
requirements. A selection that misses coverage can fail CI. Add the missing tests or widen selection
before merging. The planner never authorizes a job skip. The separate validate workflow retains
its tooling, build and lint gates.

Without per-test executed-file traces, `tests audit` cannot establish that selected tests covered a change. `impacted-checks` also
lists configured checks, but cannot select individual launches or replace the workflow gates.

## Group routing

The contract and core jobs in the entry workflow (`produce`, `verify`, `dotnet-portable`,
`test-swift-core-linux`, `test-swift-core`, DTO parity) run on every non-docs change; they also
exercise `pnpm install` and `contracts:pull`. Each of the five platform callers has
`if: needs.verify.outputs.route-<group> == 'true'`, set by `verify` with
`scripts/native-group-routing.mjs` (same diff ranges, events, and fetch rules as the Windows routes
above). `swift-patch-coverage` runs only with `swift-ui`, because it needs the UI LCOV; Swift paths
outside `swift-clients/{core,ui,test-support,tooling}` and the app files the UI tests read have no
coverage obligation (`swift-clients/apps/**` is excluded in `scripts/coverage-patch-config.mjs`).

The first matching row owns a path; a changed path selects the union of its groups.

| Path pattern                                                                                                                                                                                                                                           | Groups selected                                                      |
| ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ | -------------------------------------------------------------------- |
| `.github/actions/**`, `native-contract-tests.yml`, `contracts/**`, `.mise.toml`, `global.json`, `.nvmrc`                                                                                                                                               | all five                                                             |
| Router, `changed-file-route.mjs`, `docs-only-routing.mjs`, and the scripts `prepare-native-contract` imports                                                                                                                                           | all five                                                             |
| `.github/workflows/native-<group>.yml`                                                                                                                                                                                                                 | that group                                                           |
| `swift-clients/tooling/turnstile-test-site-keys.txt` (also read by the MAUI app)                                                                                                                                                                       | the four Swift groups and `dotnet-apps`                              |
| `swift-clients/core/**`, `ui/**`, `test-support/**`, `tooling/**`, `dev/lib/toolchain-range.sh`                                                                                                                                                        | `swift-ui`, `swift-periphery`, `android`, `apple-apps`               |
| `swift-clients/apps/android/**`                                                                                                                                                                                                                        | `android`                                                            |
| `swift-clients/apps/shared-app/**`, `macOS/**` (the UI tests read app sources, `project.yml`, `Info.plist` and `InfoPlist.strings`; the Periphery production scan reads them too)                                                                      | `swift-ui` (source tests read them), `swift-periphery`, `apple-apps` |
| `swift-clients/apps/shared-app-tests/**`, `shared-tests/**`, `iOS/**` (the UI tests read the same files)                                                                                                                                               | `swift-ui`, `apple-apps`                                             |
| `scripts/coverage-patch.mjs`, `scripts/coverage-patch-config.mjs`, `scripts/swift-ui-test-artifact.py`                                                                                                                                                 | `swift-ui`                                                           |
| `scripts/verify-ios-test-tar.py`, `ios-launch-spawn-gate.py`                                                                                                                                                                                           | `apple-apps`                                                         |
| `scripts/resolve-swift-packages.sh` (the Periphery job resolves packages with it too)                                                                                                                                                                  | `swift-periphery`, `apple-apps`                                      |
| `scripts/native-test-plan.mjs`                                                                                                                                                                                                                         | `swift-ui`, `dotnet-apps`                                            |
| `dotnet-clients/tooling/select-xcode.sh`                                                                                                                                                                                                               | `swift-ui`, `swift-periphery`, `android`, `dotnet-apps`              |
| `dotnet-clients/tooling/{harness,with-build-lock,resx-apostrophe-path}.sh`                                                                                                                                                                             | none (only `dotnet-portable` runs them)                              |
| other `dotnet-clients/**`, `.editorconfig`, `scripts/catalyst-*`, `scripts/windows-*-routing.mjs`                                                                                                                                                      | `dotnet-apps`                                                        |
| `*.md`, `docs/**`, `tests/**`, `package.json`, `pnpm-lock.yaml`, `pnpm-workspace.yaml`, lint and agent config, non-native workflows, `dev/` setup and cleanup scripts, producer-only `scripts/` (`paired-*`, `repair-*`, `validate-dependabot-*`, ...) | none                                                                 |
| Anything else                                                                                                                                                                                                                                          | all five                                                             |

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
  script that skips with `swift-ui`, so a `no-mistakes` bump reaches the coverage gate through
  `coverage:dotnet-core` only.
