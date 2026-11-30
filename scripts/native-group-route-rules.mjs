// One group per reusable native workflow; it runs only when the diff can change what it builds.
export const nativeGroups = Object.freeze([
  'swift-ui',
  'swift-periphery',
  'android',
  'apple-apps',
  'dotnet-apps',
])

const swiftGroups = Object.freeze(['swift-ui', 'swift-periphery', 'android', 'apple-apps'])

// First matching rule owns a path; a path no rule names selects EVERY group, so an unknown file
// only costs extra jobs. A pattern ending in `/` is a directory prefix, one ending in `-` a file-name
// prefix, anything else an exact path. Skips and narrowed rules come from what the native workflows
// and actions read (docs/development/native-ci-test-placement.md); tests/native-group-routing.test.mjs
// checks them against the scripts and cache keys the workflows reach.
export const routeRules = Object.freeze([
  // Every group job runs prepare-native-contract (contract-artifact.mjs, contracts-pull.mjs, imports).
  {
    groups: nativeGroups,
    paths: [
      '.github/actions/',
      '.github/workflows/native-contract-tests.yml',
      '.mise.toml',
      '.nvmrc',
      'contracts/',
      'global.json',
      'scripts/assert-extracted-localization.mjs',
      'scripts/assert-pinned-commit-on-main.mjs',
      'scripts/changed-file-route.mjs',
      'scripts/contract-artifact-fs.mjs',
      'scripts/contract-artifact-validation.mjs',
      'scripts/contract-artifact.mjs',
      'scripts/contract-config.mjs',
      'scripts/contracts-pull.mjs',
      'scripts/contracts.mjs',
      'scripts/docs-only-routing.mjs',
      'scripts/native-group-route-rules.mjs',
      'scripts/native-group-routing.mjs',
      'scripts/path-within.mjs',
      'scripts/prefixed-failure.mjs',
      'scripts/sha256.mjs',
      'scripts/stage-native-contract-files.mjs',
      'scripts/stage-native-contract.mjs',
      'scripts/validate-dependabot-dotnet-repair-shared.mjs',
      'scripts/validate-native-contract-candidate.mjs',
    ],
  },
  // A group's own workflow (native-<group>.yml).
  ...nativeGroups.map(group => ({
    groups: [group],
    paths: [`.github/workflows/native-${group}.yml`],
  })),
  // Scripts one group runs. Swift patch coverage runs only with swift-ui; test-plan-shadow is the
  // advisory plan in swift-ui and dotnet-apps.
  {
    groups: ['swift-ui'],
    paths: [
      '.coverage-rules.yml',
      'scripts/swift-coverage.mjs',
      'scripts/swift-ui-test-artifact.py',
    ],
  },
  {
    groups: ['apple-apps'],
    paths: [
      'scripts/ios-launch-spawn-gate.py',
      'scripts/resolve-swift-packages.sh',
      'scripts/verify-ios-test-tar.py',
    ],
  },
  {
    groups: ['dotnet-apps'],
    paths: [
      '.editorconfig',
      'scripts/catalyst-auth-news-evidence.mjs',
      'scripts/catalyst-notification-app-evidence.mjs',
      'scripts/catalyst-notification-evidence.mjs',
      'scripts/windows-image-preview-test-routing.mjs',
      'scripts/windows-language-model-surface-routing.mjs',
      'scripts/windows-maui-test-routing.mjs',
    ],
  },
  {
    groups: ['swift-ui', 'dotnet-apps'],
    paths: [
      'scripts/test-plan-shadow-audit.mjs',
      'scripts/test-plan-shadow-results.mjs',
      'scripts/test-plan-shadow.mjs',
    ],
  },
  // Every Swift group builds core, ui, and test-support (the Android warm key hashes them); tooling is
  // shared. The one tooling file the MAUI app also reads is listed first.
  {
    groups: [...swiftGroups, 'dotnet-apps'],
    paths: ['swift-clients/tooling/turnstile-test-site-keys.txt'],
  },
  {
    groups: swiftGroups,
    paths: [
      'dev/lib/toolchain-range.sh',
      'swift-clients/core/',
      'swift-clients/test-support/',
      'swift-clients/tooling/',
      'swift-clients/ui/',
    ],
  },
  { groups: ['android'], paths: ['swift-clients/apps/android/'] },
  // The UI tests read these app files as text (the *SourceTests files in swift-clients/ui/Tests).
  {
    groups: ['swift-ui', 'apple-apps'],
    paths: [
      'swift-clients/apps/iOS/Sources/',
      'swift-clients/apps/macOS/Sources/',
      'swift-clients/apps/shared-app-tests/',
      'swift-clients/apps/shared-app/',
      'swift-clients/apps/shared-tests/',
    ],
  },
  { groups: ['apple-apps'], paths: ['swift-clients/apps/iOS/', 'swift-clients/apps/macOS/'] },
  // select-xcode.sh picks Xcode for those jobs; the portable harness runs only in dotnet-portable.
  {
    groups: ['swift-ui', 'swift-periphery', 'android', 'dotnet-apps'],
    paths: ['dotnet-clients/tooling/select-xcode.sh'],
  },
  {
    groups: [],
    paths: [
      'dotnet-clients/tooling/harness.sh',
      'dotnet-clients/tooling/resx-apostrophe-path.sh',
      'dotnet-clients/tooling/with-build-lock.sh',
    ],
  },
  { groups: ['dotnet-apps'], paths: ['dotnet-clients/'] },
  // Read by no group job: Node tests, lint and agent config, other workflows, local developer
  // scripts, producer-only scripts, and npm manifests (every job still runs `pnpm install` through
  // prepare-native-contract; no group job runs a pnpm script).
  {
    groups: [],
    paths: [
      '.agents/',
      '.claude/',
      '.codex/',
      '.cursor/',
      '.github/dependabot.yml',
      '.github/workflows/dependabot-swift-android-repair.yml',
      '.github/workflows/paired-native-contract-attestation.yml',
      '.github/workflows/release-ios-testflight.yml',
      '.github/workflows/release-macos-unsigned.yml',
      '.github/workflows/repair-dependabot-dotnet-locks.yml',
      '.github/workflows/sentry-symbols.yml',
      '.github/workflows/swift-package-cache-macos.yml',
      '.github/workflows/validate.yml',
      '.github/zizmor.yml',
      '.gitleaks.toml',
      '.grok/',
      '.husky/',
      '.mcp.json',
      '.no-mistakes.yml',
      '.oxfmtrc.json',
      '.oxlintrc.json',
      '.pr-shepherdrc.yml',
      '.shellcheckrc',
      'LICENSE',
      'ast-grep-rules/',
      'dependency-cruiser.mjs',
      'dev/clean',
      'dev/lib/clean-build-output.sh',
      'dev/linux-doctor',
      'dev/linux-native-images.sh',
      'dev/linux-portable-tests',
      'dev/linux-quality',
      'dev/reset-worktree',
      'dev/setup-linux',
      'knip.jsonc',
      'lychee.toml',
      'package.json',
      'pnpm-lock.yaml',
      'pnpm-workspace.yaml',
      'scripts/ast-grep-scan.mjs',
      'scripts/ast-grep-without-examples.mjs',
      'scripts/classify-dependabot-swift-android-repair.mjs',
      'scripts/contract-changes.mjs',
      'scripts/contracts-diff.mjs',
      'scripts/fetch-paired-exporter-dependencies.mjs',
      'scripts/ios-release-version.mjs',
      'scripts/ios-unsigned-ipa.mjs',
      'scripts/paired-',
      'scripts/prepare-hooks.mjs',
      'scripts/repair-',
      'scripts/run-isolated-native-exporter.mjs',
      'scripts/scc-complexity.mjs',
      'scripts/swift-repair-',
      'scripts/validate-dependabot-',
      'scripts/verify-apple-privacy.py',
      'sgconfig.yml',
      'tests/',
    ],
  },
])
