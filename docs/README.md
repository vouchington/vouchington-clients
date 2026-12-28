# Documentation index

## Repository and agent setup

- [Repository overview](../README.md) introduces the native clients and their shared tooling.
- [Contributing](../CONTRIBUTING.md) covers the contribution and validation workflow.
- [Code of conduct](../CODE_OF_CONDUCT.md) describes community expectations.
- [Security policy](../SECURITY.md) explains how to report a security issue.
- [Client extraction](../MIGRATION.md) records how the native clients moved into this repository.
- [Claude Code](../.claude/README.md) describes the Claude Code configuration.
- [Codex](../.codex/README.md) describes the Codex configuration.
- [Cursor](../.cursor/README.md) describes the Cursor configuration.
- [Grok](../.grok/README.md) describes the Grok configuration.
- [Linux setup](development/linux-agent-setup.md) prepares a Linux checkout for portable work.
- [Scheduled simplification](prompts/scheduled/simplify.md) defines the scheduled repository review.

## Shared native development

- [Current client footprint](overview/architecture/reference-native-clients-current-footprint.md) maps the supported apps and shared code.
- [Native contracts](contracts.md) explains how clients consume the pinned producer contract.
- [Contract diff](development/contracts-diff.md) compares fixture and localization inputs between producer pins.
- [Paired contract evidence](development/paired-native-contract-attestation.md) explains how to verify a producer change with a client PR.
- [Native quality and test planning](development/native-quality.md) covers repository checks and changed-file test selection.
- [Host locks](development/host-locks.md) covers concurrent builds and package-manager operations on a shared machine.
- [Fresh account confirmation](development/fresh-account-confirmation.md) explains how native clients prove recent authentication.
- [Member MCP facts](development/native-mcp-facts-inventory.md) maps the facts available through the native MCP integration.
- [Native review reconciliation](development/native-review-reconciliation.md) distinguishes dispute and copyright review identities.
- [Native media parity](development/native-media-parity.md) tracks how clients handle media across platforms.

## Swift clients

- [Swift workspace instructions](../swift-clients/AGENTS.md) cover client architecture, localization, and platform boundaries.
- [Swift workspace guide](../swift-clients/README.md) explains local setup and app generation.
- [Swift prerequisites and status](../swift-clients/reference-readme-status.md) lists platform support and required tools.
- [Swift quality harness](../swift-clients/reference-readme-code-quality-harness.md) covers linting, builds, and tests.
- [Swift test authoring](../.agents/skills/swift-test-authoring/SKILL.md) covers test layout, coverage, and test doubles.
- [Android integrity and sign-in](overview/architecture/android-integrity.md) describes verifier ownership and failure handling.
- [Android workspace](../swift-clients/apps/android/README.md) covers the Swift Android host and SDK setup.
- [macOS app-shell flows](development/macos-app-shell-flows.md) explains navigation and shell flows on macOS.
- [Sign-in and News UI flows](development/native-core-ui-flows.md) describes the shared flows exercised by native tests.

## .NET clients

- [.NET workspace instructions](../dotnet-clients/AGENTS.md) cover Core and App boundaries, platform code, and localization.
- [.NET workspace guide](../dotnet-clients/README.md) explains setup and the supported app targets.
- [.NET test authoring](../.agents/skills/dotnet-test-authoring/SKILL.md) covers test placement, coverage, and selection.
- [.NET deep linking](overview/architecture/dotnet-deep-linking.md) explains how the app handles incoming links.
- [Catalyst notification acceptance](development/catalyst-notification-acceptance.md) covers notification acceptance checks on Mac Catalyst.

## CI and release

- [CI runner policy](development/ci-runners.md) explains runner selection, caching, and the merge queue.
- [Native test placement](development/native-ci-test-placement.md) explains which environments run each suite.
- [Native test routing](development/native-ci-test-placement-routing.md) covers routing groups and native test selection.
- [Frozen installs](development/reference-dependency-updates-frozen-install-policy.md) explains dependency updates and lockfile policy.
- [App-shell launch evidence](development/native-shell-launch-proof.md) explains which checks prove that the native shells launch.
- [App-shell and notification evidence](development/native-shell-notification-evidence.md) identifies the checks for cross-platform parity.
- [iOS release archive](development/ios-release-archive.md) covers archive generation and inspection.
- [macOS archive and DMG](development/macos-unsigned-archive.md) covers the unsigned package and its checks.
- [Sentry releases](development/native-sentry-releases.md) explains native release and symbol handling.
- [Android Play policy](release/android-play-policy-checklist.md) lists the decisions and evidence needed for Play Console review.
- [Android release source inventory](release/android-play-policy-checklist-source-inventory.md) maps checklist entries to app and build sources.

## Billing and privacy

- [Store billing](overview/architecture/native-store-billing.md) describes native billing and billing-provider boundaries.
- [Billing products](overview/architecture/native-store-billing-products.md) maps shipped targets, products, and SKU presentation.
- [Billing lifecycle](overview/architecture/native-store-billing-lifecycle.md) covers plan changes, recovery, and accessibility.
- [Billing evidence](overview/architecture/native-store-billing-evidence.md) maps fixtures to acceptance evidence.
- [Apple privacy inventory](development/apple-privacy-inventory.md) covers required-reason APIs and release decisions.
- [Apple privacy inventory details](development/apple-privacy-inventory-details.md) lists packaged SDKs and declared data collection.
