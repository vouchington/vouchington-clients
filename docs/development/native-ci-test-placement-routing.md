# Native Ci Test Placement Routing

The `Tests` gate follows the reusable workflows across runner changes. The Linux import check
and macOS production scan remain in `swift-periphery`. In `android`, the Linux test-library
build and the macOS host tests and app build must all pass before the cookie proof can succeed.
The existing route outputs still control when either group can be skipped.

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
