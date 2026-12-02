# Native Store Billing Products

## Shipped targets

Store code lives in the app target that owns that store. Portable Swift core stays Foundation-only.
`Voucha.Client.Core` does not reference MAUI or `Windows.Services.Store`. Shared code owns the
contract session, the outbox, and the lifecycle model. Adapters own the store SDK.

| Target                                            | Shipped floor                                         | Store API                  |
| ------------------------------------------------- | ----------------------------------------------------- | -------------------------- |
| Swift iOS and iPadOS, `ai.voucha.ios`             | iOS 17.4 (`swift-clients/apps/iOS/project.yml`)       | StoreKit 2                 |
| Swift macOS, `ai.voucha.macos`                    | macOS 14.4 (`swift-clients/apps/macOS/project.yml`)   | StoreKit 2                 |
| Swift Android, application id `ai.voucha.android` | minSdk 28, `arm64-v8a` (`swift-clients/apps/android`) | Play Billing Library 9.1.0 |
| .NET Windows                                      | `net10.0-windows10.0.26100.0`, minimum `10.0.17763.0` | `Windows.Services.Store`   |
| .NET Mac Catalyst                                 | `net10.0-maccatalyst`, minimum Mac Catalyst 15.0      | None                       |

Android's Play application id is `PRODUCT_BUNDLE_IDENTIFIER` in `swift-clients/apps/android/Skip.env`
(`ai.voucha.android`). `ANDROID_PACKAGE_NAME` is `voucha.android` and is the Kotlin package, not the
Play package used in a subscription deep link. The plans fixture uses `ai.voucha.android`.

`Windows.Services.Store` was introduced in Windows 10, version 1607 (`10.0.14393.0`). The Windows
app's `TargetPlatformMinVersion` is `10.0.17763.0`, so the app does not also target
`Windows.ApplicationModel.Store`. Mac Catalyst keeps the shared read model for parity tests and does
not call StoreKit or the Microsoft Store. The shipping Apple apps are the Swift apps. The shipping
Windows app is the MAUI Windows target. Its `ApplicationId` is `ai.voucha.dotnet`; that string is not
the Microsoft Store application id in the catalog.

Play Billing Library 9.1.0 (18 June 2026) requires Android API 23 or newer and is documented against
compile SDK 35. minSdk 28 satisfies the library floor. That compile SDK is the library floor. Google
Play's target API policy, updated 16 October 2026, requires new apps and app updates to target
Android 16 (API 36) from 31 August 2026. A granted extension runs only to 1 November 2026. This app
sets `targetSdk` from the Skip compile SDK. #89 stops if that SDK is below 35, and it does not submit
a Play build while the compile and target SDK are below 36 unless a granted extension is in force.
The Android billing dependency is `com.android.billingclient:billing-ktx:9.1.0`, added only in the
Android app module. The app does not call the Billing Choice or external-payment APIs added in 9.1.0.

## Product and SKU presentation

`GET /api/v1/memberships/plans` returns `products` and `benefit_catalog`. Each product has a canonical
`id`, `plan`, and `interval`, plus `providers[]`. A provider row has `provider`, `environment`,
`application_id`, store `product_id`, `base_plan_id`, `offer_id`, `sku_id`, and `price`. Store
`price` values in the fixture are null. The store SDK is the price source. Stripe rows are not
purchasable in the native apps. Their amounts are not shown as the native price.

The client shows a product only when one provider row matches the running store and application:

| App                  | Provider          | Application id                                 |
| -------------------- | ----------------- | ---------------------------------------------- |
| Swift iOS and iPadOS | `apple_app_store` | `ai.voucha.ios`                                |
| Swift macOS          | `apple_app_store` | `ai.voucha.macos`                              |
| Swift Android        | `google_play`     | `ai.voucha.android`                            |
| .NET Windows         | `microsoft_store` | the `microsoft_store` rows the catalog returns |

The sample plans fixture has an Apple row only for `ai.voucha.ios`, a Play row for
`ai.voucha.android`, and a Microsoft row whose `application_id` is `Voucha`. Windows selects
`microsoft_store` rows and purchases the launch payload. It does not compare that application id with
`ai.voucha.dotnet`. macOS currently has no matching row. That gap is an open decision below.

Localized store prices:

- Apple: `Product.products(for:)` then `Product.displayName`, `Product.description`, and
  `Product.displayPrice`.
- Play: `BillingClient.queryProductDetailsAsync` for `ProductType.SUBS`. The selected
  `SubscriptionOfferDetails` pricing phase supplies `PricingPhase.getFormattedPrice()`.
- Microsoft: `StoreContext.GetAssociatedStoreProductsAsync` or `GetStoreProductsAsync` for the launch
  `product_id`. The localized price is the `StorePrice` on that `StoreProduct` or `StoreSku`.

`benefit_catalog` is rendered with the existing localized benefit keys. `free` is a catalog value,
not a product. `membership: null` with no effective source is the free state.

Play offer selection uses the launch payload, not a client promotion. Find the
`SubscriptionOfferDetails` whose base plan id equals `launch.base_plan_id`. When `offer_id` is
non-null, also match that offer id. When `offer_id` is null, use the offer whose offer id is null.
Pass that offer token to `ProductDetailsParams.setOfferToken`. If nothing matches, do not launch
billing and do not substitute another offer. An empty offer token is an error in Play Billing
Library 9. The sample plans and Play launch fixtures do not describe the same product. That mismatch is
open decision 7. The two fixtures are not a verified paired Play flow.
