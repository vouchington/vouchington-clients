import assert from 'node:assert/strict'
import { readFileSync } from 'node:fs'
import test from 'node:test'
import { jobBlock as readJobBlock } from './workflow-job-block.mjs'
import {
  nativeJobBlock,
  readAllNativeWorkflows,
  readReusableWorkflow,
} from './native-workflows.mjs'

const read = path => readFileSync(new URL(`../${path}`, import.meta.url), 'utf8')
const jobBlock = (workflow, name) => readJobBlock(workflow, name, `Missing workflow job ${name}`)

test('mise, global.json, and MAUI CI select the Xcode-compatible .NET 10 SDK set', () => {
  const mise = read('.mise.toml')
  const global = JSON.parse(read('global.json'))
  const workflow = readAllNativeWorkflows()

  assert.equal(global.sdk.version, '10.0.401')
  assert.equal(global.sdk.workloadVersion, '10.0.401')
  assert.match(mise, /^dotnet = "10\.0\.401"$/mu)
  const workloadInstall = workflow.match(
    /dotnet workload install maui-maccatalyst(?:\n {10}[^\n]+)*/u,
  )?.[0]
  assert.match(workloadInstall ?? '', /--configfile dotnet-clients\/NuGet\.config/u)
  assert.doesNotMatch(workloadInstall ?? '', /--version/u)
  assert.match(workflow, /select-xcode\.sh 26\.6/u)
  assert.doesNotMatch(workflow, /actions\/setup-dotnet@/u)
  assert.match(
    workflow,
    /setup-mise-toolchain[\s\S]*?client-root: candidate-clients[\s\S]*?tool: dotnet/u,
  )
  for (const path of [
    '.github/workflows/validate.yml',
    '.github/workflows/repair-dependabot-dotnet-locks.yml',
  ]) {
    const dotnetWorkflow = read(path)
    assert.doesNotMatch(dotnetWorkflow, /actions\/setup-dotnet@/u)
    assert.match(dotnetWorkflow, /setup-mise-toolchain[\s\S]*?client-root: \.\s+tool: dotnet/u)
  }
})

test('Swift 6.4.2 and its Android SDK and NDK archives stay aligned', () => {
  const mise = read('.mise.toml')
  const images = read('dev/linux-native-images.sh')
  const workflow = readAllNativeWorkflows()
  const linuxAndroid = read('swift-clients/tooling/build-android-core.sh')
  const macAndroid = read('swift-clients/apps/android/tooling/materialize-skip-sdk.sh')
  const androidHostCompiler = read(
    'swift-clients/apps/android/tooling/verify-android-host-swift.sh',
  )
  const androidHostEntrypoint = read(
    'swift-clients/apps/android/tooling/run-android-host-swift-tests.sh',
  )
  const androidPrePush = read('swift-clients/apps/android/tooling/pre-push.sh')

  assert.match(mise, /^swift = "6\.4\.2"$/mu)
  assert.match(images, /swift:6\.4\.2-noble@sha256:[0-9a-f]{64}/u)
  assert.equal((workflow.match(/swift:6\.4\.2-noble@sha256:[0-9a-f]{64}/gu) ?? []).length, 4)
  assert.match(linuxAndroid, /SWIFT_ANDROID_SDK_VERSION="6\.4\.2"/u)
  assert.match(macAndroid, /SWIFT_VERSION="6\.4\.2"/u)
  assert.match(linuxAndroid, /ANDROID_NDK_VERSION="r30"/u)
  assert.match(
    linuxAndroid,
    /export ANDROID_NDK_HOME="\$ANDROID_NDK_PATH"[\s\S]*?setup-android-sdk\.sh[\s\S]*?swift build/u,
  )
  assert.match(macAndroid, /ANDROID_NDK_VERSION="r30"/u)
  const androidWorkflow = readReusableWorkflow('native-android')
  const androidJob = androidWorkflow.slice(
    androidWorkflow.indexOf('  build-swift-android:'),
    androidWorkflow.indexOf('  build-android-core:'),
  )
  assert.match(
    androidJob,
    /setup-mise-toolchain[\s\S]*?client-root: candidate-clients[\s\S]*?tool: swift/u,
  )
  assert.match(
    androidJob,
    /run-android-host-swift-tests\.sh\s+--package-path swift-clients\/apps\/android\s+--filter VouchaAndroidTests/u,
  )
  assert.doesNotMatch(androidJob, /mise exec swift@6\.3\.3 -- swift test/u)
  assert.match(
    androidHostEntrypoint,
    /verify-android-host-swift\.sh[\s\S]*MISE_EXEC_AUTO_INSTALL=false mise exec swift@6\.3\.3 -- swift test/u,
  )
  assert.match(androidHostEntrypoint, /--force-resolved-versions/u)
  assert.match(androidHostEntrypoint, /--disable-dependency-cache/u)
  assert.match(androidHostEntrypoint, /--disable-keychain/u)
  assert.match(androidHostEntrypoint, /--disable-netrc/u)
  assert.match(androidHostCompiler, /mise install "swift@\$expected_version"/u)
  assert.match(
    androidHostCompiler,
    /expected_version="6\.3\.3"[\s\S]*?selected_xcode_version[\s\S]*?expected_version/su,
  )
  assert.match(androidHostCompiler, /mise exec "swift@\$expected_version" -- swift --version/u)
  assert.match(
    androidPrePush,
    /run-android-host-swift-tests\.sh[\s\S]*--package-path swift-clients\/apps\/android[\s\S]*--filter VouchaAndroidTests/u,
  )
  assert.match(androidPrePush, /with-build-lock\.sh/u)
  assert.doesNotMatch(androidJob, /swiftly|Provision pinned job-scoped Swiftly/u)
  assert.match(macAndroid, /mise which swift/u)
  assert.match(macAndroid, /resolve-mise-swift-toolchain\.sh/u)
  const coreJob = nativeJobBlock('test-swift-core')
  const uiJob = nativeJobBlock('test-swift-ui')
  assert.match(coreJob, /setup-mise-toolchain[\s\S]*?tool: swift/u)
  assert.match(coreJob, /mise exec -- swift test/u)
  assert.doesNotMatch(coreJob, /VOUCHA_PERIPHERY_SWIFT_TOOLCHAIN: xcode/u)
  assert.doesNotMatch(uiJob, /setup-mise-toolchain/u)
  assert.match(uiJob, /select-xcode\.sh 26\.6[\s\S]*?xcrun swift test/u)
  const qualityAction = read('.github/actions/setup-swift-native/action.yml')
  assert.doesNotMatch(qualityAction, /mise install swift/u)
  const peripheryRef = qualityAction.match(/mise install (aqua:peripheryapp\/periphery@\S+)/u)?.[1]
  assert.ok(peripheryRef, 'setup-swift-native must install an explicitly versioned periphery')
  const nativeWorkflow = readAllNativeWorkflows()
  assert.ok(nativeWorkflow.includes(`mise exec ${peripheryRef} --`))
  const setupAction = read('.github/actions/setup-mise-toolchain/action.yml')
  assert.match(setupAction, /case "\$MISE_TOOL" in[\s\S]*?dotnet\)[\s\S]*?swift\)/u)
  assert.match(setupAction, /mise_data_dir="\$RUNNER_TEMP\/mise-data"/u)
  assert.match(setupAction, /mise ls --current --json[\s\S]*?mise exec -- swift --version/u)
  assert.doesNotMatch(setupAction, /resolve-mise-swift-toolchain\.sh/u)
})

test('Skip package and verified materializer use the same Swift-compatible release', () => {
  const manifest = read('swift-clients/apps/android/Package.swift')
  const lock = JSON.parse(read('swift-clients/apps/android/Package.resolved'))
  const materializer = read('swift-clients/apps/android/tooling/materialize-skip-sdk.sh')

  const manifestVersion = manifest.match(/skip\.git", exact: "([0-9.]+)"/u)?.[1]
  const lockedVersion = lock.pins.find(pin => pin.identity === 'skip')?.state.version
  assert.equal(manifestVersion, '1.9.26')
  assert.equal(lockedVersion, manifestVersion)
  assert.match(materializer, /SKIP_VERSION="1\.9\.26"/u)
  assert.match(materializer, /resolve-mise-swift-toolchain\.sh/u)
  assert.doesNotMatch(materializer, /swiftly/u)
})

test('portable Swift uses mise while Apple UI package operations use selected Xcode Swift', () => {
  const harness = read('swift-clients/tooling/harness.sh')
  const workflow = readAllNativeWorkflows()
  const uiJob = nativeJobBlock('test-swift-ui')
  const peripheryJob = nativeJobBlock('periphery-swift-production')
  const macAppJob = nativeJobBlock('build-macos-app')
  const iosAppJob = nativeJobBlock('build-ios-app')
  const iosBuildJob = nativeJobBlock('build-ios-tests')
  const iosX86Job = nativeJobBlock('build-ios-x86')

  assert.match(harness, /SWIFT_BIN="\$\(bash "\$SWIFT_DIR\/tooling\/resolve-mise-swift\.sh"\)"/u)
  assert.match(
    harness,
    /SWIFT_COMMAND=\(env MISE_EXEC_AUTO_INSTALL=false mise exec -- "\$SWIFT_BIN"\)/u,
  )
  assert.match(harness, /XCODE_SWIFT_COMMAND=\(xcrun swift\)/u)
  assert.match(workflow, /mise exec -- swift test --package-path swift-clients\/core/u)
  assert.match(uiJob, /select-xcode\.sh 26\.6/u)
  assert.match(uiJob, /xcrun swift test --package-path swift-clients\/ui/u)
  assert.match(peripheryJob, /select-xcode\.sh 26\.6/u)
  assert.match(macAppJob, /xcodebuild -project/u)
  assert.doesNotMatch(macAppJob, /mise exec -- swift/u)
  assert.match(iosAppJob, /needs: build-ios-tests\n[\s\S]*?runs-on: macos-latest/u)
  assert.match(iosAppJob, /prepare-native-contract/u)
  assert.match(iosAppJob, /DEVELOPER_DIR: \/Applications\/Xcode_26\.6\.app\/Contents\/Developer/u)
  assert.match(iosAppJob, /xcodebuild -version[\s\S]*?= 26\.6/u)
  assert.match(iosBuildJob, /generate\.sh iOS/u)
  assert.match(iosBuildJob, /xcodebuild -project swift-clients\/apps\/iOS\/Voucha\.xcodeproj/u)
  assert.match(
    iosX86Job,
    /-destination "platform=iOS Simulator,name=\$simulator_name,OS=\$simulator_sdk,arch=x86_64" build/u,
  )
  assert.match(
    iosBuildJob,
    /-disableAutomaticPackageResolution[\s\S]*?-onlyUsePackageVersionsFromResolvedFile/u,
  )
  assert.match(
    iosBuildJob,
    /CODE_SIGNING_ALLOWED=NO CODE_SIGNING_REQUIRED=NO CODE_SIGN_IDENTITY=""/u,
  )
  assert.match(iosAppJob, /^    timeout-minutes: 25$/mu)
})

test('Periphery scans the macOS application index without test usage', () => {
  const scan = read('swift-clients/tooling/periphery-scan.sh')
  const harness = read('swift-clients/tooling/harness.sh')
  const config = read('swift-clients/.periphery.yml')
  const peripheryJob = nativeJobBlock('periphery-swift-production')

  assert.match(scan, /xcodebuild .* -scheme Voucha/u)
  assert.match(
    scan,
    /build COMPILER_INDEX_STORE_ENABLE=YES .*SWIFT_ACTIVE_COMPILATION_CONDITIONS=$/mu,
  )
  assert.doesNotMatch(scan, /build-for-testing|--build-tests/u)
  assert.match(scan, /INDEX_STORE="\$BUILD_PATH\/Index\.noindex\/DataStore"/u)
  assert.match(scan, /--strict --index-store-path "\$INDEX_STORE"/u)
  assert.match(config, /exclude_tests: true/u)
  assert.match(config, /baseline: swift-clients\/\.periphery-baseline\.json/u)
  assert.doesNotMatch(config, /retain_public/u)
  assert.match(harness, /periphery-scan\.sh"/u)
  assert.match(peripheryJob, /bash swift-clients\/tooling\/periphery-scan\.sh/u)
})

test('Periphery builds from the restored Swift package clones instead of the network', () => {
  const scan = read('swift-clients/tooling/periphery-scan.sh')
  const peripheryJob = nativeJobBlock('periphery-swift-production')

  assert.match(
    peripheryJob,
    /uses: \.\/\.github\/actions\/resolve-swift-packages\n\s+with:\n\s+platform: macOS\n\s+source-root: candidate-clients\n(?:\s+#.*\n)?\s+clones-dir: (?<clones>.+)[\s\S]*SWIFT_PACKAGE_CLONES: \k<clones>\n[\s\S]*periphery-scan\.sh/u,
  )
  // A failed restore must fall through to the resolve step, not fail the required Tests gate.
  assert.match(
    read('.github/actions/resolve-swift-packages/action.yml'),
    /- name: Restore Swift package clones\n\s+id: clones\n(?:\s+#.*\n)?\s+continue-on-error: true\n/u,
  )
  // Periphery reports unused code in package checkouts outside a .build directory.
  assert.match(peripheryJob, /clones-dir: .+\/\.build\/SourcePackages\n/u)
  assert.match(scan, /CLONES_DIR="\$\{SWIFT_PACKAGE_CLONES:-/u)
  assert.match(scan, /RESOLUTION_FLAGS=\(-disableAutomaticPackageResolution\)/u)
  assert.match(
    scan,
    /\$\{RESOLUTION_FLAGS\[@\]\+"\$\{RESOLUTION_FLAGS\[@\]\}"\} -onlyUsePackageVersionsFromResolvedFile/u,
  )
})

test('CI checks explicit SwiftPM target imports in core and UI', () => {
  assert.match(
    nativeJobBlock('test-swift-core'),
    /swift test --package-path swift-clients\/core[\s\S]*?--explicit-target-dependency-import-check error/u,
  )
  for (const job of ['swift-core-imports', 'build-swift-ui-tests']) {
    assert.match(
      nativeJobBlock(job),
      /swift build --package-path swift-clients\/(core|ui) --build-tests[\s\S]*?--explicit-target-dependency-import-check error/u,
    )
  }
})

test('native mise setup selects only its requested SDK and Swift runtime libraries', () => {
  const action = read('.github/actions/setup-mise-toolchain/action.yml')
  const validation = read('.github/workflows/validate.yml')
  assert.match(
    action,
    /if: runner\.os == 'Linux' && inputs\.tool == 'swift'[\s\S]*?apt-get install --yes --no-install-recommends libncurses6[\s\S]*?jdx\/mise-action@/u,
  )
  const configuredTools = [...read('.mise.toml').matchAll(/^(?:"([^"]+)"|([a-z-]+))\s*=/gmu)].map(
    match => match[1] ?? match[2],
  )
  for (const tool of ['dotnet', 'swift']) {
    const disabled = action.match(new RegExp(`${tool}\\)\\s+disabled_tools='([^']+)'`, 'u'))?.[1]
    assert.ok(disabled, `${tool} has a scoped mise selection`)
    assert.deepEqual(
      disabled.split(',').sort(),
      configuredTools.filter(name => name !== tool).sort(),
    )
  }
  assert.match(
    action,
    /export MISE_DISABLE_TOOLS="\$disabled_tools"[\s\S]*?echo "MISE_DISABLE_TOOLS=\$MISE_DISABLE_TOOLS" >> "\$GITHUB_ENV"[\s\S]*?install-pinned-tool\.sh" "\$MISE_TOOL" "\$pin"/u,
  )
  const swiftLintJob = jobBlock(validation, 'swift-lint')
  assert.match(swiftLintJob, /apt-get install --yes --no-install-recommends libncurses6/u)
  const toolingLintJob = jobBlock(validation, 'tooling-lint')
  assert.doesNotMatch(toolingLintJob, /apt-get install --yes --no-install-recommends libncurses6/u)
  assert.match(
    toolingLintJob,
    /name: Run portable tooling checks\n\s+env:\n\s+MISE_DISABLE_TOOLS: dotnet,swift,swiftformat\n\s+run: pnpm run lint:portable/u,
  )
  assert.match(toolingLintJob, /mise install actionlint shellcheck github:boyter\/scc zizmor/u)
  const gitleaksJob = jobBlock(validation, 'gitleaks')
  assert.match(gitleaksJob, /mise install aqua:gitleaks\/gitleaks/u)
  assert.match(gitleaksJob, /mise --no-config where aqua:gitleaks\/gitleaks/u)
  assert.match(gitleaksJob, /"\$gitleaks_dir\/gitleaks" git/u)
  assert.doesNotMatch(gitleaksJob, /mise exec/u)
})

test('pnpm bootstrap skips only npm advisory requests without changing package gates', () => {
  for (const [path, expected] of [
    ['.github/actions/prepare-native-contract/action.yml', 1],
    ['.github/workflows/validate.yml', 2],
    ['.github/workflows/native-contract-tests.yml', 1],
  ]) {
    const contents = read(path)
    const scoped = [
      ...contents.matchAll(
        /uses: pnpm\/action-setup@[a-f0-9]{40}[^\n]*\n\s+env:\n\s+NPM_CONFIG_AUDIT: 'false'\n\s+PNPM_CONFIG_MINIMUM_RELEASE_AGE: '\d+'\n\s+with:\n\s+version: latest-12/gu,
      ),
    ]
    assert.equal(scoped.length, expected, `${path} scopes every pnpm bootstrap`)
    assert.equal(contents.split('NPM_CONFIG_AUDIT:').length - 1, expected)
  }
  assert.match(read('.github/workflows/validate.yml'), /pnpm install --frozen-lockfile/u)
})
