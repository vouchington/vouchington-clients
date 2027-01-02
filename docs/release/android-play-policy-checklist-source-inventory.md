# Android source inventory

Paths below are relative to the repository root. These are source observations; the merged
release manifest and resolved runtime dependency graph have not been audited here.

| Evidence                                                                                              | Current observation                                                                                                                                                                                                                                                                                                    | Release follow-up                                                                                                                                                   |
| ----------------------------------------------------------------------------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `swift-clients/apps/android/Android/app/src/main/AndroidManifest.xml`                                 | Active permission: `INTERNET`. Location and network-state examples are comments. Backup disabled; cleartext traffic enabled. Launcher activity exported; no app-link intent filter in this template.                                                                                                                   | Inspect merged release permissions, components, providers and network configuration, including transitive manifests.                                                |
| `com.android.billingclient:billing:9.1.0` library manifest                                            | Declares `com.android.vending.BILLING` and two non-exported activities, `ProxyBillingActivity` and `ProxyBillingActivityV2`.                                                                                                                                                                                           | Confirm the permission and both activity export flags in the signed release manifest.                                                                               |
| `swift-clients/apps/android/Android/app/build.gradle.kts`                                             | ML Kit `genai-prompt:1.0.0-beta2`, coroutines `1.10.2`, Security Crypto `1.0.0` and Play Billing `9.1.0`. Local JVM tests use JUnit `4.13.2`. AndroidX runner and AndroidX JUnit run instrumentation tests. Minimum SDK 28. The target SDK uses the generated compile SDK version. The ABI filter selects `arm64-v8a`. | Record resolved release SDK, full transitive dependency versions, SDK disclosures and release-only differences. Do not infer a numeric target SDK from the minimum. |
| `swift-clients/apps/android/Package.swift`, `Package.resolved`, `Sources/VouchaAndroid/Skip/skip.yml` | Skip 1.9.29, Skip Fuse 1.0.3, Skip Bridge 0.18.1, SkipKeychain 0.3.4 and local core/UI dependencies; generated Gradle also declares ML Kit/coroutines.                                                                                                                                                                 | Inventory generated code and packaged libraries; top-level Gradle declarations alone are incomplete.                                                                |
| `swift-clients/apps/android/Skip.env`                                                                 | Bundle/application identifier input `ai.voucha.android`, version `0.0.1`, build `1`; Kotlin package `voucha.android`.                                                                                                                                                                                                  | Confirm final Play package identity, version code and signed artifact; these are source defaults.                                                                   |
| `swift-clients/apps/android/Android/app/build.gradle.kts`                                             | API defaults to `https://voucha.ai`. Debug uses Cloudflare's always-pass test site key when no site key is supplied. Release fails without an explicit non-test site key and still requires a local signing properties file.                                                                                           | Verify the packaged public key against the approved build input. Retain the comparison result without the key or signing material.                                  |

## Android collection boundaries

The Android package target links core, API, auth, models and localization, plus Skip
dependencies. Sharing models with the Apple clients does not enable all their forms.

- Profile reads the signed-in account’s membership and product catalog from Voucha.
  Only an explicit Restore request with test products starts a Play subscription query.
  `AndroidPlayRestore.swift` submits matching purchase tokens to Voucha for verification.
  The account’s encrypted outbox retains pending evidence for retry. Check purchase history,
  identifiers, transmission and retention in the signed build before completing Data safety.
  New purchases remain disabled.
- `AndroidProfileView.swift` and `AndroidAvatarModel.swift` keep the selected photo in
  memory until discard, reset or successful save. `AvatarPickerBridge.kt` uses
  `GetContent` for one image. Save uploads the original bytes. The bounded thumbnail
  stays local. Check the upload destination, embedded metadata, visibility and retention
  separately from the persisted image requests to the placement host.
- The reviewed Android shell contains no Experience financial form. Check for any new
  credit-score or income collection before reusing Apple disclosures. Separately assess
  free-form content sent through chat.
- The target does not import the Apple Sentry startup code or the Apple landing-page
  and RSS analytics senders. Review the [Android Sentry gap](../development/native-sentry-releases.md#android-gap)
  and [current analytics boundary](../development/apple-privacy-inventory-details.md#current-analytics-boundary)
  before the artifact review. Inspect the merged package and provider traffic for
  diagnostics and interactions independently of these first-party senders.
