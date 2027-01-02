# Native store billing

This is the client architecture for Apple, Google Play, and Microsoft Store memberships.
It decides how the native apps present products, start store purchases, and recover, and how
those flows map onto the Vouchington membership contract. It does not implement billing.
[The current footprint](reference-native-clients-current-footprint.md) remains presentation-only
until #89 lands.

Vouchington stays the entitlement authority. A store sheet can take payment. Only `memberships/me`
changes the plan the app shows as effective. Issue #88 and Vouchington plan
[#10630](https://github.com/jonathanong/filaments/issues/10630) are the source of this boundary.
The [fixture map](native-store-billing-evidence.md#fixture-map) includes the verification examples
published in [Vouchington #11772](https://github.com/vouchington/vouchington/pull/11772).

## Invariants

- Purchase and restore stay inside the platform store UI for that target.
- The apps do not host a WebView, embedded checkout, Stripe Checkout session, or Stripe billing
  portal for membership billing.
- The apps submit store evidence. They do not validate receipts, keep provider secrets, or choose
  the effective plan.
- Pending, owned, conflict, rejected, retry, refund, revocation, and reconciliation states come
  from the contract. The screen does not send the person to a support queue.
- Relaunch, device change, duplicate delivery, delayed store state, and a backend outage converge
  by retrying the same client work and reading the server again.

## Shipped targets

See [shipped targets](native-store-billing-products.md#shipped-targets).

## Shared contract session

Both cores implement one session. Adapters supply store identifiers and evidence bytes. They do not
interpret them.

1. `GET /api/v1/memberships/plans` loads the catalog.
2. The person chooses a canonical product. The client generates one idempotency UUID for that attempt
   and posts `POST /api/v1/membership-purchase-intents` with `provider`, canonical `product_id`, and
   `idempotency_key`.
3. `201` returns a typed `launch` payload. `409` returns `CONFLICT`, `eligible_at`, and `management`.
   The client does not open a store sheet after `409`.
4. The adapter runs the store UI with the launch payload.
5. On store success, the client posts `POST /api/v1/membership-verifications` with `provider`,
   `idempotency_key`, `evidence`, and the purchase-intent id when the purchase started from an intent.
   A new submission returns `202`. An exact replay returns `200` and the same verification.
6. The client polls `GET /api/v1/membership-verifications/:verificationId` until `status` is
   `verified`, `conflict`, or `rejected`, and refreshes `GET /api/v1/memberships/me`.
7. Queue retry timing is internal and the response carries no retry deadline. The wait backs off
   from 1 second through 2, 4, and 8 seconds, then every 15 seconds. Foreground and a store update refresh immediately. The poll stops when the verification
   is terminal.

Retries of one attempt reuse its idempotency key. A new store transaction, a new Play token, or a
refreshed Microsoft key pair is a new submission with a new key. The sample Apple fixture reuses one
UUID for the idempotency key, the intent id, and `app_account_token`. The client still generates the
idempotency key. It copies `app_account_token` from the launch payload after the response.

The secure outbox holds unsent evidence in the Keychain, the Android encrypted store, or MAUI
`SecureStorage`. After `202` or a replay `200`, the client removes the request.
Swift remembers the accepted Apple key. Windows removes the request without saving its key.
A new signature for the same Apple transaction and intent gets its own key even
when the earlier submission is still pending. An interrupted submission keeps its original key.

There is one exception for a refused Apple submission with a purchase intent. If the server returns
`422 INVALID_INPUT`, Swift checks the current session and removes that request from the account’s
outbox. It reports the failure without recording acceptance or finishing the StoreKit transaction.
Evidence, purchase tokens and Store ID keys stay out of logs and ordinary preferences.

A launch whose `kind` is `stripe_checkout` is not opened. Native clients do not post `provider:
stripe`. A `409` whose destination is `billing_portal` shows `eligible_at` and does not start a
portal session.

## Product and SKU presentation

See [product and sku presentation](native-store-billing-products.md#product-and-sku-presentation).

## Apple StoreKit 2

Used from the Swift iOS and macOS app targets:

- `Product.products(for:)`
- `Product.purchase(options:)`
- `Product.PurchaseOption.appAccountToken(_:)`
- `Product.PurchaseResult.success`, `.userCancelled`, and `.pending`
- `VerificationResult.jwsRepresentation` for both `.verified` and `.unverified`
- `Transaction.updates`, `Transaction.unfinished`, and `Transaction.currentEntitlements`
- `Transaction.appAccountToken`, `Transaction.ownershipType`, `Transaction.finish()`
- `AppStore.sync()`
- `AppStore.showManageSubscriptions(in:)` on iOS and iPadOS

`Product.purchase(options: [.appAccountToken(uuid)])` uses the UUID from
`launch.app_account_token`. The client does not create that UUID. In the Apple purchase-intent
fixture and in Vouchington `getNativeMembershipLaunch`, that value is the purchase-intent id.

Direct purchases require the token. Family Sharing does not. `Transaction.ownershipType.purchased`
is the purchaser. `Transaction.ownershipType.familyShared` is a family member's own transaction, and
`appAccountToken` may be nil. The client still submits `jwsRepresentation`. It does not copy a token
onto another account and it does not decode the JWS. Any other ownership value, including a value the
SDK may surface later, is submitted the same way and is not a local entitlement. Vouchington accepts
family access only for `FAMILY_SHARED` evidence and does not expect an app account token on it.

Purchase results:

- `.success` submits `jwsRepresentation` with the purchase-intent id. `.verified` and `.unverified`
  both submit. Neither one changes the effective plan.
- `.userCancelled` submits nothing.
- `.pending` is Ask to Buy or another interrupted approval. Submit nothing until `Transaction.updates`
  delivers a transaction. The plan stays unchanged.

`Transaction.finish()` runs after the verification post returns `202` or replay `200`, including when
the later status is `rejected` or `conflict`. The server has the evidence then. A failed post leaves
the transaction unfinished.

In the test rollout, only an explicit tap on Restore purchases starts iOS recovery. Before showing
the button and again before calling StoreKit, the app requires a nonempty iOS catalog whose Apple
entries all use the test environment. Restore calls `AppStore.sync()`, which may prompt for App
Store credentials, then walks `Transaction.unfinished` and `Transaction.currentEntitlements`.
It ignores production transactions even if a product ID matches. Only a fresh `memberships/me`
response changes the displayed plan.

The future launch recovery design starts `Transaction.updates` and walks unfinished transactions
and current entitlements without calling `AppStore.sync()`. It remains disabled during test rollout.
Renewal, revocation, and an Ask to Buy approval arrive through `Transaction.updates`. Each new
transaction is a new evidence submission. `revocationDate` is a reason to submit and refresh. It does
not by itself remove the plan. The screen changes when `memberships/me` changes.

Upgrade, downgrade, and crossgrade are a new purchase in the same App Store subscription group.
Apple applies the timing: an upgrade is immediate, a downgrade waits until the next renewal, and a
crossgrade depends on duration. The client purchases the product id from the new intent. It does not
compute the tier change. iOS and iPadOS cancellation and subscription management use
`AppStore.showManageSubscriptions(in: UIWindowScene)`, which does not need a subscription-group id.
Apple documents that this sheet is not available on macOS, including Mac Catalyst and iOS apps
running on a Mac. On macOS, open the Apple subscriptions page in the system browser.

## Google Play Billing Library 9.1.0

Used from the Android app module:

- `BillingClient.newBuilder`, `PurchasesUpdatedListener`, `startConnection`
- `enablePendingPurchases(PendingPurchasesParams.newBuilder().enableOneTimeProducts().build())`
- `enableAutoServiceReconnection()`
- `queryProductDetailsAsync` and `launchBillingFlow`
- `queryPurchasesAsync` for `ProductType.SUBS`
- `Purchase.getPurchaseToken()`, `getPurchaseState()`, `isAcknowledged()`, and
  `getPendingPurchaseUpdate()`
- `BillingFlowParams.setObfuscatedAccountId`
- `BillingFlowParams.setSubscriptionUpdateParams`
- `SubscriptionUpdateParams.setOldPurchaseToken`
- `BillingFlowParams.ProductDetailsParams.setOfferToken`
- `BillingFlowParams.ProductDetailsParams.setSubscriptionProductReplacementParams`
- `SubscriptionProductReplacementParams.setOldProductId` and `setReplacementMode`

`enablePendingPurchases` uses the parameterized API because Library 9 removed the no-argument method.
`enableOneTimeProducts()` is required to build those params. `enablePrepaidPlans()` is not called.
Google documents subscription pending transactions, including `PendingPurchaseUpdate`, for prepaid
plans only, and the published plans fixture has no prepaid base plan. Membership queries still
request `ProductType.SUBS` only. `setObfuscatedAccountId` receives
`launch.obfuscated_account_id` unchanged. The server sends the hex SHA-256 of the user id, which is
64 characters. The client does not hash it again.

The client does not call `BillingClient.acknowledgePurchase`. Vouchington acknowledges a verified
purchased subscription once. `Purchase.isAcknowledged() == false` with state `PURCHASED` is the
finishing state on screen. Entitlement still comes from `memberships/me`.

An auto-renewing purchase is not treated as pending-capable. If Play still returns `PENDING` or
`PendingPurchaseUpdate`, the client submits the pending transaction's token and does not change the
plan. For a `PendingPurchaseUpdate`, that token is
`Purchase.getPendingPurchaseUpdate().getPurchaseToken()`, the new purchase, not the top-level token
of the subscription the person already owns. An ordinary `PENDING` purchase uses its top-level
`getPurchaseToken()`. When Play moves the purchase to `PURCHASED`, `PurchasesUpdatedListener` runs
and the client submits the new top-level token. Entitlement still comes from `memberships/me`.

`linkedPurchaseToken` is a field on the Play Developer subscriptions resource. The client does not
read it and does not send it. The client submits `Purchase.getPurchaseToken()` for the new purchase.
Vouchington follows the replacement chain. For a replacement launch, Library 9 uses both levels.
`SubscriptionProductReplacementParams.setOldProductId` is the Play product id from
`queryPurchasesAsync`, and `setReplacementMode` is the item-level mode. The purchase being replaced
is identified by `BillingFlowParams.setSubscriptionUpdateParams` with
`SubscriptionUpdateParams.setOldPurchaseToken` set to that same purchase's `getPurchaseToken()`.
The client keeps that token only for the launch. It is not a verification field.
`SubscriptionUpdateParams.setSubscriptionReplacementMode` is not called. Once any product sets
`setSubscriptionProductReplacementParams`, that older mode setter has no effect, and its integer
constants differ from `SubscriptionProductReplacementParams.ReplacementMode`. Those product-level
values are `WITH_TIME_PRORATION` 1, `CHARGE_PRORATED_PRICE` 2, `WITHOUT_PRORATION` 3,
`CHARGE_FULL_PRICE` 4, `DEFERRED` 5, and `KEEP_EXISTING` 6. The server selects
`with_time_proration` for upgrades and `deferred` for downgrades. The client maps these to the
product-level constants and rejects unknown values. Without a mode, a purchase that would replace an owned subscription does not call
`launchBillingFlow`.

Restore and RTDN recovery use the same query. The client does not subscribe to Pub/Sub. Vouchington
receives Real-time developer notifications, fetches authoritative subscription state, and projects
`memberships/me`. The test rollout limits `queryPurchasesAsync` to explicit Restore requests for test
products. Automatic queries at launch or from `PurchasesUpdatedListener` belong to a later rollout.
After submission the client refreshes `memberships/me` before showing an entitlement change.
`ITEM_ALREADY_OWNED` uses that same query. `USER_CANCELED` submits nothing. `SERVICE_UNAVAILABLE`,
`NETWORK_ERROR`, and `BILLING_UNAVAILABLE` keep the intent and retry. `enableAutoServiceReconnection`
covers a dropped Play connection.

Cancellation opens the Play subscriptions center as an Android view intent, not a WebView:

`https://play.google.com/store/account/subscriptions?sku=<play-product-id>&package=ai.voucha.android`

The product id is the Play product id of the owned subscription. The package is the application id,
not `voucha.android`. If the Play Store cannot handle the intent, the control is inactive.

## Microsoft Store

Used from the Windows MAUI target, on the UI thread for purchase UI:

- `StoreContext.GetDefault()`
- `WinRT.Interop.InitializeWithWindow.Initialize(storeContext, windowHandle)` before any call that
  shows UI. `StoreContext` implements `IInitializeWithWindow`. The handle is the MAUI window HWND.
- `RequestPurchaseAsync(storeId)` and `StoreSku.RequestPurchaseAsync()`
- `GetAssociatedStoreProductsAsync`, `GetStoreProductsAsync`, and `GetUserCollectionAsync`
- `GetAppLicenseAsync`
- `GetCustomerCollectionsIdAsync(serviceTicket, publisherUserId)`
- `GetCustomerPurchaseIdAsync(serviceTicket, publisherUserId)`
- `StorePurchaseStatus`: `Succeeded`, `AlreadyPurchased`, `NotPurchased`, `NetworkError`,
  `ServerError`

`POST /api/v1/memberships/microsoft-store/service-tickets` has an empty body and returns
`collections_service_ticket`, `purchase_service_ticket`, `publisher_user_id`, and `expires_at`. The
client passes `publisher_user_id` through and does not invent one. It then calls
`GetCustomerCollectionsIdAsync` and `GetCustomerPurchaseIdAsync`. Microsoft documents both returned
Store ID keys as valid for 30 days. The service ticket is a separate, shorter credential bounded by
`expires_at`.

`GetUserCollectionAsync` and `GetAppLicenseAsync` tell the client what the Store currently lists for
this install. They do not change the effective plan. Billing state, including active, canceled,
expired, revoked, and dunning, is read by Vouchington from the collections and recurrence services with
those keys. The client does not call the Microsoft collections, purchase, or change-billing-state
REST APIs.

Purchase result handling:

- `Succeeded` and `AlreadyPurchased` mint or reuse unsent keys and submit evidence with the launch
  `product_id` and `sku_id`.
- `NotPurchased` submits nothing.
- `NetworkError` and `ServerError` keep the intent and retry.

Restore walks `GetUserCollectionAsync` for subscription add-ons, mints fresh keys when needed, and
submits evidence for owned subscription products that the server has not yet accepted.

Credential expiry recovery is automatic. Refresh the service ticket when `expires_at` has passed, when
a stored key is older than 30 days, on launch while a Microsoft source or outbox item exists, and
after a Microsoft verification returns `invalid_evidence`. A refreshed key pair is a new verification
submission. The screen does not extend access past `access_ends_at` on `memberships/me`. A failed
refresh keeps the last server snapshot and retries.

Vouchington plan #10630 has no Microsoft in-place SKU migration in v1. The client does not send a
replacement or change-billing request. A different SKU is a new purchase intent. `409` shows
`eligible_at`. There is no `StoreContext` method that cancels a subscription. Customer cancellation
is documented by Microsoft on the account services page. Open that page in the system browser.

Pass `launch.product_id` to `RequestPurchaseAsync`. Each product has one purchasable SKU.
Preserve `sku_id` unchanged alongside the product ID in the verification evidence.

## Upgrade, downgrade, and cancel

See [upgrade, downgrade, and cancel](native-store-billing-lifecycle.md#upgrade-downgrade-and-cancel).

## Pending, interrupted, and offline recovery

See [pending, interrupted, and offline recovery](native-store-billing-lifecycle.md#pending-interrupted-and-offline-recovery).

## Lifecycle UX and accessibility

See [lifecycle ux and accessibility](native-store-billing-lifecycle.md#lifecycle-ux-and-accessibility).

## Fixture map

See [fixture map](native-store-billing-evidence.md#fixture-map).

## Evidence required for #89

See [evidence required for #89](native-store-billing-evidence.md#evidence-required-for-89).

## Implementation tasks for #89

Start with the read model and purchase session. Test each provider adapter against its published
contract before enabling purchases.

1. **Shared read model.** Decode the plans, both `memberships/me` fixtures, and the four verification
   status fixtures in Swift core and .NET core. Render the lifecycle states in the existing native
   shells. No store SDK.
2. **Shared purchase session.** Implement intent, `409`, verification post, polling, replay, and the
   secure outbox behind an adapter interface. Test with the published fixture bodies. The adapter is
   a fake in this task.
3. **Apple adapter, iOS and iPadOS.** StoreKit 2 purchase, restore, updates, family-shared
   submission, and `showManageSubscriptions(in:)`.
4. **Apple adapter, macOS.** Use separate macOS products. Enable purchase and restore only after
   the server selects the correct application for the catalog and purchase intent.
5. **Play adapter.** Billing Library 9.1.0 in the Android app: products, purchase, unexpected
   pending without `enablePrepaidPlans()`, acknowledgement visibility, query-based restore, and the
   subscriptions deep link. The Play submission uses target API 36 unless a granted extension is in
   force. Match the Plus catalog row to the launch payload. Replacement also needs the server mode.
6. **Microsoft adapter.** Windows target only: service tickets, both Store ID keys, purchase,
   collection restore, and credential refresh. Manage subscriptions in the system browser.
7. **Accessibility pass.** Apply the lifecycle labels and announcements to every shell that the
   preceding tasks enabled.
8. **Provider sandbox.** Record the sandbox rows above as separate evidence. This task does not
   block the design, and unit tests do not close it.

## Store decisions and remaining dependencies

[Vouchington #11772](https://github.com/vouchington/vouchington/pull/11772) publishes the verification
examples. Apple sends the StoreKit JWS in `signed_transaction_info`. Play sends `purchase_token`.
Microsoft sends both Store ID keys, publisher user ID, product ID and SKU ID.

- Apple keeps separate product catalogs for `ai.voucha.ios` and `ai.voucha.macos`. Never submit a
  macOS purchase under the iOS application ID. A missing application row disables purchase.
- Management opens [Apple subscriptions](https://apps.apple.com/account/subscriptions) on macOS
  and [Microsoft services](https://account.microsoft.com/services) on Windows in the system browser.
  These links manage existing subscriptions. Purchases still use the native store.
- Pair the Play Plus example with `ai.voucha.android`, `voucha.plus.monthly` and base plan
  `monthly`. Verify all three and the canonical product before launch. A Pro row cannot substitute
  for Plus. For replacements, wait for an explicit server mode and the owned purchase token.
- Microsoft uses one purchasable SKU per product. Buy by product ID and retain the SKU for verification.

#89 tracks implementation and provider sandbox checks. A synthetic catalog example does not
establish that the corresponding product is available for purchase.

## Sources

- [StoreKit `Product`](https://developer.apple.com/documentation/storekit/product)
- [StoreKit `Transaction`](https://developer.apple.com/documentation/storekit/transaction), including
  `updates`, `unfinished`, `currentEntitlements`, `jwsRepresentation`, and `finish()`
- [`AppStore.sync()`](<https://developer.apple.com/documentation/storekit/appstore/sync()>)
- [`AppStore.showManageSubscriptions(in:)`](<https://developer.apple.com/documentation/storekit/appstore/showmanagesubscriptions(in:)>)
- [Family Sharing](https://developer.apple.com/documentation/storekit/supporting-family-sharing-in-your-app)
- [Play Billing integration](https://developer.android.com/google/play/billing/integrate) and
  [Library 9.1.0](https://developer.android.com/google/play/billing/release-notes)
- [Play subscriptions](https://developer.android.com/google/play/billing/subscriptions), including
  prepaid pending purchases, `linkedPurchaseToken`, and the subscriptions deep link
- [Play target API level requirement](https://developer.android.com/google/play/requirements/target-sdk)
- [`PendingPurchasesParams.Builder`](https://developer.android.com/reference/com/android/billingclient/api/PendingPurchasesParams.Builder)
- [`SubscriptionProductReplacementParams`](https://developer.android.com/reference/com/android/billingclient/api/BillingFlowParams.ProductDetailsParams.SubscriptionProductReplacementParams)
- [`StoreContext`](https://learn.microsoft.com/en-us/uwp/api/windows.services.store.storecontext)
- [`GetCustomerCollectionsIdAsync`](https://learn.microsoft.com/en-us/uwp/api/windows.services.store.storecontext.getcustomercollectionsidasync)
  and [`GetCustomerPurchaseIdAsync`](https://learn.microsoft.com/en-us/uwp/api/windows.services.store.storecontext.getcustomerpurchaseidasync)
- [`StorePurchaseStatus`](https://learn.microsoft.com/en-us/uwp/api/windows.services.store.storepurchasestatus)
- [Display WinRT UI objects that depend on CoreWindow](https://learn.microsoft.com/en-us/windows/apps/develop/ui-input/display-ui-objects)
- [Microsoft subscription add-ons](https://learn.microsoft.com/en-us/windows/uwp/monetize/enable-subscription-add-ons-for-your-app)
