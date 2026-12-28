# Apple privacy inventory

Source inventory for the Swift iOS and macOS apps, reviewed on 2026-12-01 against
`b06f7cd2`. The dependency pins below reflect `ca59b4a6`. Release archive and
App Store Connect review are listed below. The Experience financial form and account-linked
credit information were rechecked against `42ff76f9` on 2026-12-27.

## Required-reason APIs

The direct Swift uses below remain covered by the existing reasons. Apple's
[current API/category definitions](https://developer.apple.com/documentation/bundleresources/app-privacy-configuration/nsprivacyaccessedapitypes/nsprivacyaccessedapitype)
associate app-private defaults with `CA92.1` and local elapsed-time calculations with
`35F9.1`.

| Symbol         | Category                                     | Reason   | Production files                                                                                                                                                                                                                                                                                    |
| -------------- | -------------------------------------------- | -------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `UserDefaults` | `NSPrivacyAccessedAPICategoryUserDefaults`   | `CA92.1` | `swift-clients/apps/shared-app/ViewModelFactory.swift`, `swift-clients/core/Sources/VouchaCore/NativeBlueskyLinkStore.swift`, `swift-clients/core/Sources/VouchaCore/NativeBlueskyLinkPersistence.swift`, `swift-clients/ui/Sources/VouchaFeatures/NativeParity/NativeCommentThreadViewModel.swift` |
| `systemUptime` | `NSPrivacyAccessedAPICategorySystemBootTime` | `35F9.1` | `swift-clients/core/Sources/VouchaAPI/MemberMCPClient.swift`                                                                                                                                                                                                                                        |

`ViewModelFactory` reads the iOS request-signing preference. Bluesky link state uses
app-private defaults; production pending OAuth state uses keychain storage. Signed-out
comment-collapse preferences use app-private defaults; signed-in collapse state uses
server bookmarks. `MemberMCPRetryCooldown` uses uptime only for local retry deadlines;
it does not send boot time off device.

Both app manifests declare these two categories. `VouchaCore` and `VouchaFeatures`
declare only user defaults; `VouchaAPI` declares only system boot time. Their package
targets copy `PrivacyInfo.xcprivacy` into resource bundles. Third-party SDK reasons
remain in the SDK's own bundled manifest, rather than being added to app declarations.

The bounded source guard scans shipped Swift under apps/core/UI, excluding tests and
build/dependency directories. It is a conservative symbol/call inventory, not a full
Swift semantic analyzer: a new match requires source review. No new direct file-time,
volume-capacity, or active-keyboard use was found in this audit. File-size reads,
`DispatchTime.now().uptimeNanoseconds`, and `ProcessInfo.environment`/`arguments` are
not treated as the covered APIs merely because they involve files or time.

## Packaged dependencies

See [packaged dependencies](apple-privacy-inventory-details.md#packaged-dependencies).

## Collected data in the app manifests

See [collected data in the app manifests](apple-privacy-inventory-details.md#collected-data-in-the-app-manifests).

## Export and owner/release determinations

`ITSAppUsesNonExemptEncryption` remains false in both Apple Info.plists and project
settings. Shipped code uses HTTPS/ATS, swift-crypto/CryptoKit, App Attest, and keychain
services. This preserves repository metadata; the owner must confirm the appropriate
export-compliance answers for the actual selected distribution path.

## Open decisions

These remain outside repository-only completion. They must be listed in the release
review and resolved by the owner; the manifests do not silently answer them.

- **Account deletion and retention:** `SettingsViewModel+ManagementActions.swift`
  sends `deleteUser` and handles immediate deletion versus a deletion request. Confirm
  all account types, retained records, third-party deletion, and the store's deletion
  requirements before making a compliance claim.
- **Purchases and financial disclosures:** membership checkout and billing portal links
  remain server/web flows; no StoreKit integration was found. Confirm the selected
  storefront/distribution rules, payment-provider data access, purchase-history and
  payment-data answers. The Experience form submits credit-score and income
  ranges. Review how posts and optional profile updates for a household member are
  retained, displayed and deleted. Review dynamic MCP financial tools separately.
- **Names, sessions, and other data:** determine whether display names contain legal
  names, how `st`/`dt` credentials and App Attest identifiers appear in store answers,
  whether retained server search/social-graph data requires additional categories,
  and whether optional external support-email collection needs disclosure. The Swift
  settings support action is a `mailto:` link, not an in-app support-ticket POST.
- **SDK diagnostics:** reconcile Sentry's vendor-declared OtherDiagnosticData and its
  effective linkage/purposes with the configured release and the server-side retention
  policy. The app's linked crash/performance declarations already preserve the owner's
  stated decision; do not treat the SDK's default unlinked rows as proof of anonymity.
- **Analytics identity:** confirm whether pre-sign-in installation-ID events link to
  the account on sign-in and how the identifier rotates or clears. Confirm any
  additional event scope and review its producer contract and disclosures before it ships.
- **Store review:** choose final age-rating, user-generated-content/moderation, privacy
  policy/deletion links, and privacy/export questionnaire answers. Recheck push-token
  collection if Apple targets gain remote-notification registration.
- **Signed artifacts and App Store Connect:** build each selected release artifact with
  owner-provided configuration/signing; inspect its aggregate privacy report and submit
  the final answers in App Store Connect.

## Static and artifact verification

Run from the repository root:

```sh
node --test tests/apple-privacy-manifest.test.mjs
python3 scripts/verify-apple-privacy.py --source-root .
python3 scripts/verify-apple-privacy.py --source-root . --artifact /path/to/Voucha.app
python3 scripts/verify-apple-privacy.py --source-root . --artifact /path/to/Voucha.xcarchive
```

The Node tests run in the existing Validate suite on Linux. They verify reason maps,
collection types/linkage/tracking/purposes, app/package resource wiring, and the bounded
source inventory. Positive iOS/macOS app/archive fixtures and negative malformed,
missing-resource, reason, and policy cases exercise the portable plist checker.
The artifact check inspects actual bundle resources, including Sentry's pinned SDK
reason declarations; source configuration tests alone do not establish packaging.

Generate projects only after `pnpm run contracts:pull`, using
`bash swift-clients/tooling/generate.sh macOS` and the equivalent `iOS` command.
The earlier unsigned macOS Debug packaging check found all three first-party resource
bundles, the embedded Sentry manifest and `swift-crypto_Crypto.bundle`. The final
release configuration and signed artifacts require their own review.
[Packaging evidence from PR #623](https://github.com/vouchington/vouchington-clients/pull/623).

For the official aggregate report, archive the final configured target in Xcode,
then use **Organizer → archive context menu → Generate Privacy Report** and review the
PDF alongside the SDK manifests. Apple's [documented report workflow](https://developer.apple.com/documentation/bundleresources/describing-data-use-in-privacy-manifests)
is an Xcode Organizer action; this runbook does not invent an `xcodebuild` export flag.
A structurally valid plist or a local bundle check does not establish that the
App Store Connect answers, encryption attestation, or final signed archive agree.
