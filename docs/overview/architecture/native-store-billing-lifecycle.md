# Native Store Billing Lifecycle

## Upgrade, downgrade, and cancel

Same-provider changes follow the store. Cross-provider purchase attempts stop at `409` and do not
open a second store.

| Store     | Upgrade and downgrade                                                                                         | Cancel                                                                                                 |
| --------- | ------------------------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------ |
| Apple     | Purchase the new product id. Apple applies subscription-group timing.                                         | iOS and iPadOS: `showManageSubscriptions(in:)`. macOS opens Apple subscriptions in the system browser. |
| Play      | Product replacement params plus `setOldPurchaseToken` when a mode is supplied. The new token is the evidence. | Play subscriptions deep link.                                                                          |
| Microsoft | No in-place change. A new intent purchases another SKU when the server returns `201`.                         | Windows opens Microsoft services in the system browser.                                                |

A pending switch on `memberships/me` (`pending.switches[]` with `eligible_at`) stays visible until
that source becomes effective. The client does not promote `is_effective: false` to the current plan.

## Pending, interrupted, and offline recovery

| Situation                                                      | Client behavior                                                                                                                                         |
| -------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Store approval pending (Ask to Buy, unexpected Play `PENDING`) | Show pending. Submit the pending Play token, using the nested token for `PendingPurchaseUpdate`. Submit Apple evidence only after a transaction exists. |
| Store UI cancelled                                             | Clear the in-flight sheet. Keep the last `memberships/me`.                                                                                              |
| Network or store outage before payment                         | Keep the purchase-intent idempotency key and retry the launch.                                                                                          |
| Apple intent refused with `422 INVALID_INPUT`                  | Remove that request from the current account’s outbox. Report failure and leave the StoreKit transaction unfinished.                                    |
| Other submission failure                                       | Keep the secure outbox entry and retry with its original verification key.                                                                              |
| App relaunch or new device                                     | Refresh `memberships/me`. Apple and Play recovery require an explicit Restore action and test products. Check the Microsoft collection on Windows.      |
| Backend delay                                                  | Show the verification `pending` state; keep the default backoff.                                                                                        |
| Refund, revocation, or renewal                                 | Submit the new observation. Render the next `memberships/me` source status.                                                                             |
| Expired Microsoft keys                                         | Mint a new pair and submit a new verification.                                                                                                          |

The last successful `memberships/me` may stay on screen during an outage, labeled as the last
confirmed server snapshot. It is not a newly granted plan.

## Lifecycle UX and accessibility

The visible plan is `membership.plan` when `membership` is non-null. Sources, switches, verifications,
and financial operations explain how that plan was reached. They do not override it.

The lifecycle fixture is the contract example: `membership` is null, a revoked Stripe Plus source is
not effective, an Apple Pro source is active at the store but `is_effective` is false until
`2027-01-01`, one grant is pending, one automatic refund is pending, a Play verification is
`conflict` with `competing_direct_source`, and a Microsoft verification is `rejected` with
`wrong_account`. A second Play verification is `rejected` with `provider_unavailable`. The screen
shows free or the last effective plan, the future switch, the pending refund, and all three
verification outcomes together.

| Screen state                                 | Contract source                                                                                                                       |
| -------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------- |
| Free                                         | `native.memberships.me.default.json`: `membership`, `management`, and `sources` empty                                                 |
| Catalog and store price                      | `native.memberships.plans.default.json` plus the store price API                                                                      |
| Purchase in flight                           | Local, after `201` and before the store result                                                                                        |
| Store pending                                | Apple `.pending`, or an unexpected Play `PurchaseState.PENDING`                                                                       |
| Verification pending                         | `verification-status.pending` and the `202` verification body, `status: pending`                                                      |
| Verified, waiting for projection             | `verification-status.verified`, `reason_code: verified`, then refresh `memberships/me`                                                |
| Conflict                                     | `verification-status.conflict`, `reason_code: competing_direct_source`; purchase-intent `409`                                         |
| Rejected                                     | `verification-status.rejected`, `reason_code: wrong_account` in the fixture                                                           |
| Effective plan                               | `membership.status`: `active`, `cancelled`, `expired`, `past_due`, or `paused`                                                        |
| Source revoked, paused, or not yet effective | `sources[]` in `native.memberships.me.lifecycle.default.json`                                                                         |
| Scheduled renewal                            | `sources[].renewal` and `should_auto_renew`                                                                                           |
| Pending grant, switch, or refund             | `pending.grants`, `pending.switches`, `pending.financial_operations`                                                                  |
| Management                                   | `management.destination`: `apple_subscriptions`, `google_play_subscriptions`, `microsoft_services_subscriptions`, or `billing_portal` |

Other documented verification reason codes, from the request contract, use the same rejected or
conflict presentation: `expired`, `invalid_evidence`, `missing_account_token`, `purchase_pending`,
`revoked`, `stale_evidence`, `wrong_application`, `wrong_environment`, and `wrong_product`.
`purchase_pending` stays on the pending screen rather than the rejected screen. Financial operation
kinds are `automatic_refund`, `administrator_refund`, `ineligible_purchase_reversal`,
`cancel_source`, and `collision_resolution`, with status `pending` or `failed`.

An operation leaves `pending.financial_operations` once it completes. An `administrator_refund`
shows the state of the whole refund: it stays `pending` while the server retries it, and leaves the
list when it succeeds or an administrator closes it. It has no `failed` state today. For the other
kinds, `failed` means that the last attempt failed.

Every state has a text label. Color is not the only signal. Purchase, restore, and manage controls
are buttons with localized accessibility names and hints. A disabled control exposes why it is
disabled, including a future `eligible_at`. Status changes use an accessibility announcement. Copy
goes through `UiMessageKey` on Swift and generated MAUI resources on .NET. The apps do not show a
contact-support recovery string.
