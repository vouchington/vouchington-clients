# Apple Privacy Inventory Details

## Packaged dependencies

The table follows the committed Core and UI `Package.resolved` files and the
generated iOS and macOS `Package.resolved` files.

| Package       | Version / revision                                  | Shipping and manifest evidence                                                                                                                          |
| ------------- | --------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------- |
| swift-crypto  | 5.4.0 / `df01f95c89b1e93435419ed15ffd51c9d98293db`  | Core/UI locks. The shipped `Crypto` product includes its privacy resource on Darwin.                                                                    |
| swift-asn1    | 1.7.1 / `a9a5efd40eaf558a2bcd48d64b1d1646be686008`  | Transitive lockfile pin through swift-crypto. `CryptoExtras` links `SwiftASN1`. The apps select `Crypto`.                                               |
| SwiftSoup     | 2.15.0 / `0f2673d141da653f5a0747525524dbed72dbc4ff` | UI lock, used by `VouchaDesignSystem`. No standalone privacy manifest.                                                                                  |
| ViewInspector | 0.10.5 / `2dacb6e514be19379c605a5a11564d0f3fea89d9` | Test-only; not a product dependency of either app.                                                                                                      |
| sentry-cocoa  | 9.31.0 / `2f64c77f77514acd01780d1aac86ae75b7fccd04` | Both app projects pin the version. `swift-clients/tooling/generate.sh` injects this revision into the generated app lock. Core/UI do not import Sentry. |

The `Crypto` product's privacy manifest declares no collection, tracking or required-reason APIs.
[Pinned swift-crypto manifest](https://github.com/apple/swift-crypto/blob/df01f95c89b1e93435419ed15ffd51c9d98293db/Sources/Crypto/PrivacyInfo.xcprivacy).

The pinned Sentry xcframework's iOS and macOS manifests declare user
defaults (`CA92.1`), boot time (`35F9.1`), and file timestamps (`C617.1`). Its vendor
collection rows are CrashData, PerformanceData, and OtherDiagnosticData, nontracking
and vendor-declared unlinked, for AppFunctionality. Do not replace the SDK manifest
with the app's manifest or assume that its default linkage describes the configured
app integration. The app explicitly declares `NSPrivacyCollectedDataTypeCrashData` and
`NSPrivacyCollectedDataTypePerformanceData` as linked because it
adds the opaque account ID. Effective linkage of the SDK's other diagnostics remains
part of the [release-owner's open decisions](apple-privacy-inventory.md#open-decisions).
[Pinned Sentry SDK release](https://github.com/getsentry/sentry-cocoa/releases/tag/9.31.0).

`SentryAppSupport.swift` and `SentryLaunchPlan.swift` start Sentry only with a valid
configured `VOUCHA_SENTRY_DSN`. Default PII is disabled; performance sampling is 0.1
when enabled. Event, breadcrumb, and span projections scrub sensitive request data.
`SentryAccountBinding` clears or replaces the bound opaque ID when account ownership
changes. Email and username are not Sentry user properties.

## Collected data in the app manifests

Every app row is linked to the user and not used for tracking. Purposes are listed
explicitly below; package manifests have no app-level collection rows. All five
first-party manifests set tracking false and omit tracking domains. The declarations
cover configured collection even when a particular build has no Sentry DSN.

Apple's [data-type identifiers](https://developer.apple.com/documentation/bundleresources/app-privacy-configuration/nsprivacycollecteddatatypes/nsprivacycollecteddatatype)
and [purpose identifiers](https://developer.apple.com/documentation/bundleresources/app-privacy-configuration/nsprivacycollecteddatatypes/nsprivacycollecteddatatypepurposes)
are the source for the strings below. These are declarations supported by observed
native behavior, not final store questionnaire answers.

| Manifest suffix (`NSPrivacyCollectedDataType…`) | Purpose                     | Source evidence                                                                                                                                                                                                                                                                                                            |
| ----------------------------------------------- | --------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `EmailAddress`                                  | AppFunctionality            | Settings email verification and signed-in email identity.                                                                                                                                                                                                                                                                  |
| `UserID`                                        | AppFunctionality, Analytics | Account identity and authenticated first-party product signals.                                                                                                                                                                                                                                                            |
| `DeviceID`                                      | AppFunctionality            | Server `dt` cookie persistence and App Attest key submission.                                                                                                                                                                                                                                                              |
| `PhotosorVideos`                                | AppFunctionality            | User-selected profile, post, and topic image uploads. Apple's token uses lowercase `or`.                                                                                                                                                                                                                                   |
| `OtherUserContent`                              | AppFunctionality            | Posts, comments, profile markdown, and other member-authored API content.                                                                                                                                                                                                                                                  |
| `CreditInfo`                                    | AppFunctionality            | `ExperienceFinanceFields.swift` lets a member select a credit-score range. `ExperienceFinances.swift` sends `credit_score_range` with the post and can copy changes to the selected financial profile.                                                                                                                     |
| `OtherFinancialInfo`                            | AppFunctionality            | Experience forms can include stated income and credit limits. `PaymentCardDraft.updateBody` and `PaymentCardService.update` submit credit-limit amounts; `SpendingCategoryDraft` and `SpendingCategoryService` submit budget amounts and frequency. No full payment-card number or CVV form is established by these paths. |
| `CrashData`                                     | AppFunctionality            | Configured Sentry crash/error reporting with the opaque account ID.                                                                                                                                                                                                                                                        |
| `PerformanceData`                               | AppFunctionality            | Configured Sentry traces, with the approved account linkage.                                                                                                                                                                                                                                                               |
| `ProductInteraction`                            | Analytics                   | Signed-in page views, reader actions, playback starts, link clicks and filter choices. The authenticated session links them to the account.                                                                                                                                                                                |
| `EmailsOrTextMessages`                          | AppFunctionality            | `DirectMessagesViewModel+Mutations.swift` submits member text through `Endpoint+Messages.swift`; private in-app messages are a distinct category from public content.                                                                                                                                                      |

[Apple’s data type list](https://developer.apple.com/documentation/bundleresources/app-privacy-configuration/nsprivacycollecteddatatypes/nsprivacycollecteddatatype)
distinguishes credit information from other financial information. The post submission
and optional profile save use the signed-in session. `NativeExperienceFields+Profile.swift`
lets the member select an eligible household subject. The profile save toggle controls
that additional write. Leaving it off still submits the fields included in the post.
The manifests declare this use as linked to the user for app functionality, with tracking off.

### Current analytics boundary

The [Swift event queue](../../swift-clients/ui/Sources/VouchaFeatures/ProductEventQueue.swift)
batches signed-in activity for `POST /api/v1/events`. It checks Global Privacy Control
before queuing and before dispatch. It discards pending events when the session changes.
Both Apple app manifests declare linked ProductInteraction for Analytics with tracking disabled.

The [event definitions](../../swift-clients/core/Sources/VouchaAPI/Endpoint+ProductSignals.swift)
use different fields for each interaction.

- Page views identify the kind of page and its ID. Landing clicks identify the item and
  optionally a group member. Article, source and Hacker News clicks use the relevant post,
  RSS item, story or comment IDs. They omit the destination URL.
- Opening an RSS item identifies that item. Playback starts identify the RSS item or post.
- Filter choices carry a surface, filter name and selected value. The apps exclude submitted
  search text while [retention enforcement](https://github.com/vouchington/vouchington/issues/1952)
  is pending. Typing and automatic searches do not generate search events.

The [request builder](../../swift-clients/core/Sources/VouchaAPI/APIClient.swift) sets
`x-voucha-client`, `x-voucha-platform` and `x-voucha-app-version` on the request. These
values are outside the event body. The server associates the batch with the authenticated
session. Event properties omit email, username, IP address, free-form content, referrer and
campaign strings.

For builds containing the [reader parity changes](https://github.com/vouchington/vouchington-clients/issues/1654),
also check post, topic and profile page IDs, and list impressions with item ID, position and
applicable scope. Only an explicit Done action in the Swift reader counts as a button close.
Back, swipe-back and temporary disappearance do not count.

The approved design uses account identity while signed in and an opaque installation
ID before sign-in. The shipped Swift senders emit events only while signed in.
Pre-sign-in event linkage at sign-in and identifier rotation or clearing still need
producer and owner review. The approved design is first-party and nontracking.
[Analytics identity decision](https://github.com/vouchington/vouchington-clients/issues/478#issuecomment-6356380394).
