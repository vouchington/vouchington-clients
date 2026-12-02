# Native store billing

This is the client architecture for Apple, Google Play, and Microsoft Store memberships.
It decides how the native apps present products, start store purchases, and recover, and how
those flows map onto the Vouchington membership contract. It does not implement billing.
[The current footprint](reference-native-clients-current-footprint.md) remains presentation-only
until #89 lands.

Vouchington stays the entitlement authority. A store sheet can take payment. Only `memberships/me`
changes the plan the app shows as effective. Issue #88 and Vouchington plan
[#10630](https://github.com/jonathanong/filaments/issues/10630) are the source of this boundary.
The fixtures below were read from Vouchington commit `d9a5b03f8d0f00f861bbf6d75891689bef3e2ac2`.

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
`SecureStorage`. It is removed after `202` or replay `200`. Evidence, purchase tokens, and Store ID
keys are not written to logs or ordinary preferences.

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
the transaction unfinished. `Transaction.updates` starts at launch. Launch and explicit Restore also
walk `Transaction.unfinished` and `Transaction.currentEntitlements` and submit any transaction not yet
accepted. `AppStore.sync()` runs only from the Restore control, because Apple documents that it
prompts for App Store credentials. Reinstall and a new device already expose current entitlements
without `sync()`.

Renewal, revocation, and an Ask to Buy approval arrive through `Transaction.updates`. Each new
transaction is a new evidence submission. `revocationDate` is a reason to submit and refresh. It does
not by itself remove the plan. The screen changes when `memberships/me` changes.

Upgrade, downgrade, and crossgrade are a new purchase in the same App Store subscription group.
Apple applies the timing: an upgrade is immediate, a downgrade waits until the next renewal, and a
crossgrade depends on duration. The client purchases the product id from the new intent. It does not
compute the tier change. iOS and iPadOS cancellation and subscription management use
`AppStore.showManageSubscriptions(in: UIWindowScene)`, which does not need a subscription-group id.
Apple documents that this sheet is not available on macOS, including Mac Catalyst and iOS apps
running on a Mac. The macOS management action is an open decision below.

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
`CHARGE_FULL_PRICE` 4, `DEFERRED` 5, and `KEEP_EXISTING` 6. Which mode to send is an open decision
below. Without a mode, a purchase that would replace an owned subscription does not call
`launchBillingFlow`.

Restore and RTDN recovery use the same query. The client does not subscribe to Pub/Sub. Vouchington
receives Real-time developer notifications, fetches authoritative subscription state, and projects
`memberships/me`. The client calls `queryPurchasesAsync` at launch, from Restore, and from
`PurchasesUpdatedListener`, submits tokens that are not yet accepted, and refreshes `memberships/me`.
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
is documented by Microsoft on the account services page. Whether the Windows app may open that page
is an open decision below.

Which launch field is the argument to `RequestPurchaseAsync` is also open. The sample Microsoft
product id `9NBLGGH4V0Q1` has the shape of a Store ID. The sample `sku_id` is `0010`. Both values are
submitted to Vouchington with the Store ID keys once the evidence fixture exists. The purchase UI needs
one Store ID.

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

These are ordered. A later task can start only after the tasks it names are merged. Open decisions
gate the tasks that name them. Tasks 1 and 2 are not gated.

1. **Shared read model.** Decode the plans, both `memberships/me` fixtures, and the four verification
   status fixtures in Swift core and .NET core. Render the lifecycle states in the existing native
   shells. No store SDK.
2. **Shared purchase session.** Implement intent, `409`, verification post, polling, replay, and the
   secure outbox behind an adapter interface. Test with the published fixture bodies. The adapter is
   a fake in this task.
3. **Apple adapter, iOS and iPadOS.** StoreKit 2 purchase, restore, updates, family-shared
   submission, and `showManageSubscriptions(in:)`. Gated on open decision 1.
4. **Apple adapter, macOS.** Same StoreKit purchase and restore behavior. Gated on open decisions 1
   and 3. Management UI is gated on open decision 4.
5. **Play adapter.** Billing Library 9.1.0 in the Android app: products, purchase, unexpected
   pending without `enablePrepaidPlans()`, acknowledgement visibility, query-based restore, and the
   subscriptions deep link. The Play submission uses target API 36 unless a granted extension is in
   force. Fixture-backed catalog-to-launch selection is gated on open decision 7. Until it is resolved,
   the adapter fails closed and tests do not treat the two Play fixtures as a paired flow. Replacement
   launch is gated on open decisions 2, 5, and 7.
6. **Microsoft adapter.** Windows target only: service tickets, both Store ID keys, purchase,
   collection restore, and credential refresh. Gated on open decisions 2 and 6. The management
   control is gated on open decision 4.
7. **Accessibility pass.** Apply the lifecycle labels and announcements to every shell that the
   preceding tasks enabled.
8. **Provider sandbox.** Record the sandbox rows above as separate evidence. This task does not
   block the design, and unit tests do not close it.

#89 stays open while any open decision below remains. Tasks 1 and 2 can proceed.

## Open decisions for the user

### 1. Apple evidence field name

The published verification request uses `evidence.signed_transaction`. The Apple verifier in the same
Vouchington commit accepts only `evidence.signed_transaction_info`
(`backend/services/memberships/apple/types.mts`). StoreKit's signed value is
`VerificationResult.jwsRepresentation`.

- Option A: change the fixture to `signed_transaction_info` and have the client send that.
- Option B: change the verifier to accept `signed_transaction`.
- Option C: accept both keys on the server.

Recommendation: option A. One key, matching the verifier that already exists, with the fixture updated
in Vouchington before #89 submits Apple evidence.

### 2. Play and Microsoft verification request fixtures

Play evidence in the server parser is `purchase_token`. Microsoft evidence is
`collections_store_id_key`, `purchase_store_id_key`, `publisher_user_id`, `product_id`, and `sku_id`,
with optional recovery ids. No native fixture publishes those request bodies. The OpenAPI evidence
schema is an open object.

- Option A: Vouchington publishes those request fixtures, matching the parsers, before the adapters
  submit evidence.
- Option B: #89 treats the server parsers as the contract without new fixtures.

Recommendation: option A. The native contract is the fixture set, not an untyped object.

### 3. macOS App Store application id

The macOS bundle id is `ai.voucha.macos`. The plans fixture has an `apple_app_store` row only for
`ai.voucha.ios`.

- Option A: add an `ai.voucha.macos` provider row, with its own product ids, before macOS can purchase.
- Option B: put macOS and iOS on one bundle id and one row.
- Option C: leave macOS as status and plan presentation until a later release.

Recommendation: option A. The repository already ships two bundle ids. macOS must not submit
transactions under the iOS application id.

### 4. macOS and Windows subscription management

iOS can present `AppStore.showManageSubscriptions(in:)`. Play can open the documented subscriptions
deep link. Apple documents no macOS management sheet. Microsoft documents customer cancellation at
`https://account.microsoft.com/services` and does not provide a `StoreContext` cancel method. The web
client uses `https://apps.apple.com/account/subscriptions` and `https://account.microsoft.com/services`.

- Option A: the OS opens those two HTTPS pages in the system handler. The app does not embed them.
- Option B: macOS and Windows show status and `eligible_at` only, with no external page.
- Option C: embed the pages in a WebView.

Recommendation: option A. These are the provider account pages, not checkout. Option C conflicts with
the no-WebView invariant.

### 5. Play replacement mode

Vouchington asks for prorated Play upgrades and deferred downgrades. The purchase-intent launch payload
has no replacement mode. Library 9 expresses the choice on `SubscriptionProductReplacementParams`, and
its constants differ from the deprecated `SubscriptionUpdateParams` values.

- Option A: Vouchington adds an explicit mode to the Play launch payload. The client sets
  `setReplacementMode` only from that field, `setOldProductId` from the owned Play product, and
  `setOldPurchaseToken` from that purchase's token returned by `queryPurchasesAsync`.
- Option B: the client ranks Plus and Pro itself and chooses `WITH_TIME_PRORATION` or `DEFERRED`.
- Option C: v1 Play purchases never replace an owned subscription.

Recommendation: option A, with `with_time_proration` for an upgrade and `deferred` for a downgrade.
The server already decides eligibility. The client should not rank plans.

### 6. Microsoft purchase Store ID

`RequestPurchaseAsync(string)` takes a Store ID. The sample launch `product_id` looks like a Store
ID and `sku_id` looks like a Partner Center SKU id. Both must be available to the server evidence
submission.

- Option A: purchase `launch.product_id` with `RequestPurchaseAsync`, and pass `sku_id` through to
  evidence unchanged. One catalog row per purchasable SKU.
- Option B: load the product, find a `StoreSku` whose id equals `sku_id`, and call
  `StoreSku.RequestPurchaseAsync()`.

Recommendation: option A, unless Vouchington states that `sku_id` is itself a Store ID. The client does
not guess a SKU match that the fixture does not define.

### 7. Play catalog row and launch payload mismatch

The published Play samples do not form one flow. In `native.memberships.plans.default.json`, canonical
Plus (`00000000-0000-7000-8000-000000000701`) has only the `apple_app_store` row and a Stripe row. The
only `google_play` row belongs to canonical Pro (`00000000-0000-7000-8000-000000000702`): application
id `ai.voucha.android`, product id `voucha.pro.monthly`, base plan `monthly`. In
`native.memberships.purchase-intent.google.default.json`, canonical product `...0701` returns a Play
launch with product id `voucha.plus.monthly` and base plan `monthly`. No Play catalog row exists for
`...0701`, so nothing in the catalog matches that launch SKU.

Until this is resolved the pair is unverified. The client does not select a different SKU, map the Pro
row to the Plus intent, or infer a row from the plan name. A Play launch whose canonical product has no
matching `google_play` row for `ai.voucha.android`, or whose `product_id` and `base_plan_id` differ from
that row, does not open billing. The product is shown as unavailable.

- Option A: Vouchington corrects the plans fixture so canonical `...0701` has a Play row with
  `voucha.plus.monthly` and base plan `monthly`, matching the launch fixture.
- Option B: Vouchington corrects the launch fixture so it returns the Play row's `voucha.pro.monthly`
  for the canonical product that owns it.
- Option C: Vouchington states that the launch payload may legitimately differ from the catalog row, and
  defines which one wins.

Recommendation: option A or B, chosen by Vouchington, so the two fixtures pair on canonical product id,
store product id, and base plan id. The client then checks that the launch matches the selected row
before it queries Play and fails closed on any difference. The fixture-backed Play adapter test in task
5 waits for this.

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
