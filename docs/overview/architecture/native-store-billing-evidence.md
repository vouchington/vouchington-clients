# Native Store Billing Evidence

## Fixture map

| Flow                                         | Fixture path under `api-fixtures/v1/responses/`                                                                                                                                                                                                               | HTTP                                                             |
| -------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | ---------------------------------------------------------------- |
| Plans and provider SKUs                      | `native.memberships.plans.default.json`                                                                                                                                                                                                                       | `GET /api/v1/memberships/plans` `200`                            |
| Empty current membership                     | `native.memberships.me.default.json`                                                                                                                                                                                                                          | `GET /api/v1/memberships/me` `200`                               |
| Lifecycle, revocation, future switch, refund | `native.memberships.me.lifecycle.default.json`                                                                                                                                                                                                                | `GET /api/v1/memberships/me` `200`                               |
| Apple launch                                 | `native.memberships.purchase-intent.apple.default.json`                                                                                                                                                                                                       | `POST /api/v1/membership-purchase-intents` `201`                 |
| Play launch                                  | `native.memberships.purchase-intent.google.default.json`                                                                                                                                                                                                      | same route `201`                                                 |
| Microsoft launch                             | `native.memberships.purchase-intent.microsoft.default.json`                                                                                                                                                                                                   | same route `201`                                                 |
| Ineligible launch                            | `native.memberships.purchase-intent.conflict.default.json`                                                                                                                                                                                                    | same route `409`                                                 |
| Stripe launch, not used by native purchase   | `native.memberships.purchase-intent.stripe.default.json`                                                                                                                                                                                                      | same route `201`                                                 |
| Accepted Apple evidence                      | `native.memberships.verification.pending.default.json`                                                                                                                                                                                                        | `POST /api/v1/membership-verifications` `202`                    |
| Status pending, verified, conflict, rejected | `native.memberships.verification-status.pending.default.json`, `native.memberships.verification-status.verified.default.json`, `native.memberships.verification-status.conflict.default.json`, `native.memberships.verification-status.rejected.default.json` | `GET /api/v1/membership-verifications/:verificationId` `200`     |
| Microsoft service tickets                    | `native.memberships.microsoft.service-tickets.default.json`                                                                                                                                                                                                   | `POST /api/v1/memberships/microsoft-store/service-tickets` `200` |

[Vouchington #11772](https://github.com/vouchington/vouchington/pull/11772) publishes the three
verification examples in `api-fixtures/v1/manifest.json`. Match each entry's `requestBody` to its
own pending response in `responses/`. Each example includes `provider`, `idempotency_key`,
`purchase_intent_id` and an `evidence` object.

- `native.memberships.verification.pending.default` uses `apple_app_store` and
  `signed_transaction_info`. A Family Sharing observation omits `purchase_intent_id`.
- `native.memberships.verification.pending.google` uses `google_play` and `purchase_token`.
- `native.memberships.verification.pending.microsoft` uses `microsoft_store` and
  `collections_store_id_key`, `purchase_store_id_key`, `publisher_user_id`, `product_id` and `sku_id`.
  Keep the SKU as a string so a value such as `0010` retains its leading zeros.

The accepted submission and the verified status example describe different verification IDs.
A scripted test that advances one submission through both states must keep the ID returned by the
POST when serving the status GET. Decode the original response fixtures independently as well.

## Evidence required for #89

Unit tests use fixtures and store doubles. Integration tests run the shared session against a scripted
HTTP stack and the adapter boundary. Provider-sandbox runs are separate and are not implied by a
green unit run.

| Case                  | Unit                                                                                                                                                       | Integration                                                    | Provider sandbox                                                                  |
| --------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------- | -------------------------------------------------------------- | --------------------------------------------------------------------------------- |
| Purchase              | Launch payload mapping, `201` decoding, evidence outbox                                                                                                    | Intent, store double success, `202`, then `memberships/me`     | StoreKit purchase, Play license-tester purchase, Microsoft Store sandbox purchase |
| Restore               | Unfinished Apple transactions, Play `queryPurchasesAsync`, Microsoft collection                                                                            | Restore control resubmits only missing evidence                | Sandbox restore on a second install                                               |
| Replacement           | No Play replacement call without a mode; a launched replacement includes `setOldPurchaseToken`; Apple purchases the new product id                         | `409` does not open a sheet; `201` does                        | Apple subscription-group change and a Play replacement once a mode exists         |
| Pending               | Apple `.pending` submits nothing; an unexpected Play `PENDING` submits its pending token, nested for `PendingPurchaseUpdate`, and does not become the plan | Poll stays on `purchase_pending`                               | Ask to Buy. Prepaid Play plans are out of scope                                   |
| Recovery              | Outbox survives relaunch; Microsoft refresh after `invalid_evidence`                                                                                       | Backoff                                                        | Airplane mode, then the same purchase completing                                  |
| Refund and revocation | `sources[].status` `revoked` and `pending.financial_operations`                                                                                            | Lifecycle fixture renders refund and revocation together       | Store refund and family-sharing revoke                                            |
| Renewal               | A new transaction id gets a new idempotency key                                                                                                            | `should_auto_renew` and `renewal` render from `memberships/me` | Sandbox renewal for each store                                                    |

StoreKit Testing in Xcode, Play test tracks, and the Microsoft Store sandbox are the sandbox tools.
This decision records no sandbox run.

## Apple staging gate

Before enabling `apple_app_store_enabled` in production, record the
[staging checks for Apple's server library 4.x](https://github.com/vouchington/vouchington-clients/issues/89#issuecomment-8099734445).
The first check requires App Store Connect access and a server API key. It can run before a signed
client is available.

- Send Apple's test notification to `/api/v1/memberships/apple-app-store/notifications` and confirm
  the staging server verifies its signature.
- Make a sandbox purchase in the signed app. Confirm the server verifies the transaction and the
  resulting membership appears in `GET /api/v1/memberships/me`.
- Exercise a sandbox renewal and a refund. Confirm the backend retrieves transaction history and
  subscription status from Apple, then check the membership projection after each change.

Record the staging build and the outcome of each check without including credentials, signed
transactions or purchase tokens.
