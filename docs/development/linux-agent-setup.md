# Linux agent setup for portable native work

This setup supports editing both clients and running their portable Core tests on Linux. SwiftUI,
Xcode generation, Periphery, MAUI App tests, Mac Catalyst smoke, and Darwin/Security tests still
require macOS. The [CI placement policy](native-ci-test-placement.md) explains the split.

The host or machine profile must first provide Node.js 26+, pnpm 12, jq, Docker, and mise at or
above the CI pin in [setup-mise](../../.github/actions/setup-mise/action.yml) (older mise releases
refuse to install Swift without experimental mode; `mise self-update` fixes that). The repository's
mise configuration pins .NET SDK 10.0.401 and Swift 6.4.2, and `mise install` installs both. The host
checks also accept a later patch of the same minor (`~10.0.401` and `~6.4.2`; see
[toolchain-range.sh](../../dev/lib/toolchain-range.sh)). The root
[global.json](../../global.json) remains the .NET SDK and workload policy source. Linux builds only
the portable solution, so the .NET harness turns off the workload resolver there, as the Linux CI
jobs do, and a fresh SDK needs no `dotnet workload restore`.
Docker runs the same pinned Swift 6.4.2, SwiftFormat, and SwiftLint images as CI. Use an x86_64
Linux host if you also need the opt-in Android Core cross-compile: its NDK path is currently
`toolchains/llvm/prebuilt/linux-x86_64/bin/clang`.

Supply the path to a **complete** Vouchington checkout explicitly. The repository scripts do not
discover or fetch one. Choose an absent or empty output directory outside both checkouts. Create
its parent first so setup can resolve the parent physically and reject symlink paths into a source
checkout:

```sh
mkdir -p "$HOME/.cache/voucha-native"
./dev/setup-linux \
  --producer-root /absolute/path/to/vouchington \
  --stage-root "$HOME/.cache/voucha-native/native-contract-stage"
```

Setup installs the checkout's mise-managed .NET and Swift toolchains, verifies host versions and
Docker, runs `pnpm install --frozen-lockfile`, installs the remaining pinned mise tools, restores
the portable .NET solution in locked mode, stages the
producer's native exporter against this client checkout, and runs `contracts:pull` on that stage
so the (gitignored) generated localization exists. Without a producer checkout, a plain
`pnpm run contracts:pull` fetches the commit pinned in `contracts/vouchington.json` instead. If the
exporter reports a missing package, install the producer
checkout's frozen dependencies there explicitly and rerun setup with a new empty stage. The stage
root must then be passed explicitly to each fixture
check or test process:

```sh
./dev/linux-doctor --stage-root "$HOME/.cache/voucha-native/native-contract-stage"
./dev/linux-portable-tests --stage-root "$HOME/.cache/voucha-native/native-contract-stage"
./dev/linux-quality
```

Machine wrappers may use `./dev/linux-doctor --stage-root /absolute/stage --setup-ready` as a
postcondition check for an unchanged managed checkout. This additionally verifies
the frozen pnpm lock installation, pinned mise tools, portable .NET restore assets, and all pinned
Swift container images. The regular doctor checks only host compatibility and contract parity.
Machine wrappers must also compare both client and explicit producer checkout revisions with the
revisions they used for setup; the stage manifest does not record either Git revision. If either
changed, rerun setup with a fresh empty stage before using `--no-restore` tests. The readiness
check itself rejects dirty setup and portable .NET restore inputs; it also verifies restore assets
exist. The wrapper's revision check covers committed project changes since setup.

`linux-portable-tests` runs the CI-aligned Swift `test-support` and Core tests in the pinned
container and .NET `Voucha.DotNet.sln` Core tests on the host. The Linux Swift Core invocation
excludes the fixture round-trip method that uses Darwin-only `XCTContext`; the macOS job runs that
method. `linux-quality` invokes the canonical `pnpm run quality:check`. On Linux, the Swift harness
runs pinned SwiftFormat and SwiftLint containers without network or checkout write access; on macOS,
it keeps native tooling. The pre-push hook uses this same native lint path, so a host SwiftLint
installation is not required.

For changed-file planning, use `pnpm run test:plan:swift --base origin/main --head HEAD` and
`pnpm run test:plan:dotnet --base origin/main --head HEAD`. For uncommitted changes, pass one or
more `--changed-file` arguments. A planner can select SwiftUI or MAUI App tests: send those
commands to a Mac rather than claiming a Linux skip as coverage. Do not treat a missing baseline,
missing contract stage, or unavailable tool as an empty test selection.
