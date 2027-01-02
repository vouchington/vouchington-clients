# Native Client Current Footprint

This page records what the native clients implement. See
[Native Client Strategy](https://github.com/vouchington/vouchington/blob/main/docs/overview/architecture/native-clients.md)
for the rules. Track or report gaps in [client issues](https://github.com/vouchington/vouchington-clients/issues).

## Swift

- `swift-clients/core` is the Foundation-only portable package for API transport, authentication,
  persistence contracts, pagination state, and local-model connection policy.
- `swift-clients/ui` contains SwiftUI presentation and generated localization resources.
- `swift-clients/apps` contains platform heads. Xcode projects are generated from the checked-in
  `project.yml` files; generated projects and build products are not committed.
- Apple clients use App Attest for supported CAPTCHA-gated actions and the native Turnstile
  challenge only for unsupported devices or failed attestation. Android uses the Swift shell and
  the same portable core rather than a WebView fallback.

## .NET

- [`dotnet-clients/Voucha.DotNet.sln`](https://github.com/vouchington/vouchington-clients/tree/main/dotnet-clients)
  owns the portable .NET client CI.
- The MAUI app targets `net10.0-maccatalyst` and `net10.0-windows10.0.26100.0`. Mac Catalyst is
  the current smoke-build proxy; Windows is the product target and is built locally until a
  supported Windows runner is available.
- `Voucha.Client.Core` owns typed API services, authentication, persistence/session contracts,
  pagination, and view models. `Voucha.Client.App` owns the thin MAUI shell and platform adapters.
- Posts, referral links, sources, topics, friends, notifications, chat, support, and settings
  surfaces are native MAUI views backed by portable C# services. Native routes must not fall back
  to a browser or WebView.

## Shared native behavior

- Household invitations have native owner and invitee controls in Swift and .NET: invite by
  username with an optional relationship, browse and revoke sent invitations, and accept or
  decline received invitations. Notification activation reaches the received invitation list.
  Rows use the embedded usernames with a translated member fallback, never an identity UUID.
  Both lists forward opaque cursors and retain loaded rows on continuation failures.
- Both clients forward opaque `after` cursors, append pages by stable entity id, preserve rows on
  continuation failure, and reset traversal when filters change. The API and parity requirements
  are defined by Vouchington's [pagination contract](https://github.com/vouchington/vouchington/blob/main/docs/overview/architecture/pagination.md).
- Story rows retain their first displayed primary article. The preview shows official and
  followed articles from personalized `story_expansions` first, then the remaining prefetched
  articles from `story_member_pages`. Expanding uses this preview without a request. Only the
  member page supplies a continuation cursor. Load more appends up to 25 members through the
  scoped story endpoint while preserving rows on delay, failure, and retry.
  The localized count shows the number loaded with `+` until traversal is
  exhausted, then uses the exact singular or plural. Repeated stories on later feed pages retain
  the displayed preview and cursor. Shared deliveries remain standalone and use the existing
  item-id deduplication. This contract is coordinated through
  [Vouchington #990](https://github.com/vouchington/vouchington/issues/990).
- Native chat supports OS-managed language models and local OpenAI-compatible Responses API
  endpoints. Endpoint profiles, bearer credentials, and selected provider ids remain device-local;
  local generation is text-only and never silently falls back to another provider.
- Session cookies are stored through platform-secure stores and keyed by API origin. Native OAuth,
  passkey, and deep-link callbacks remain inside their platform app boundaries.
- An explicit HTTP 403 `BOT_CHALLENGE_REQUIRED` response with action `bot-challenge.mutation`
  can open the existing provider-controlled Turnstile challenge. After a fresh proof, the native
  transports replay the captured mutation method, URL, and body bytes once with
  `x-voucha-bot-challenge-token`. Cancellation, session changes, unrelated failures, and another
  challenge do not trigger another attempt. Analytics delivery does not open an interactive
  challenge. This implements the Turnstile proof slice of
  [#486](https://github.com/vouchington/vouchington-clients/issues/486); dedicated generic App Attest
  proof and its assertion-order acceptance remain separate from existing route-specific attestation.
- Existing email, linked-provider, and Bluesky settings changes use the
  [fresh account confirmation component](../../development/fresh-account-confirmation.md).
  Confirmation carries a one-use producer proof for the initiating account, device, and session;
  it does not create a new login or MFA assurance. Google SDK confirmation and the existing
  Windows passkey assertion gap remain fail-closed. Passkey and authenticator management screens remain
  outside this component's scope.
- Public landing pages render native item actions in Swift and .NET. Signed-in viewers send one
  visit per activation and a click for each item activation, including the outer item and member
  identifiers for topic-group entries. The clients batch these with RSS source and focused-item views
  in `POST /api/v1/events`. Post, topic and public profile overview visits use the resolved entity
  ID. Refreshing the same page for the same account does not repeat the visit. A new viewer on a
  visible MAUI post or profile counts after the new account loads it successfully.
  The clients also report external article, post source and Hacker News clicks
  using existing content IDs. The server attributes the batch to the session. Each batch contains at
  most 100 events and has a delivery deadline. Navigation proceeds independently. Signed-out views
  and requests with Global Privacy Control enabled send no analytics. App-open,
  foreground, and pre-sign-in installation identity/linkage remain owner and producer decisions in
  [#478](https://github.com/vouchington/vouchington-clients/issues/478). The clients use no advertising
  identifier or tracking permission for these events.
- PostgreSQL API helpers support separate classifier-result and export-request partition ranges,
  including optional DEFAULT-row budgets. Omitted ranges retain the monthly partition requests.
  Both view models can prepare and confirm an immutable range request with session guards;
  these entry points are not wired to rendered controls. Leaving the PostgreSQL screen cancels
  pending range work. Operator range inputs and localized confirmations remain blocked on
  Vouchington-owned copy and native consumer claims in
  [#497](https://github.com/vouchington/vouchington-clients/issues/497). The `engineering-core`
  parity status remains partial.
- Direct media playback is native where a direct URL is available. Embed-only media keeps its
  explicit external-source action and does not launch a browser as an implicit playback route.
- Subscription screens are status and plan presentation only. Purchase, cancellation, and store
  evidence submission are specified by [Native store billing](native-store-billing.md) and are not
  implemented yet. Receipt validation stays on the server.

## Ownership boundaries

The [native transport and Keychain threat model](native-transport-and-keychain-threat-model.md)
records the rationale for Apple client hardening decisions.

Vouchington produces the shared API fixtures and localization contract, consumed at the commit pinned
in `contracts/vouchington.json` through `contracts:pull` and `VOUCHA_CONTRACT_ROOT`. It also owns cross-surface route, pagination, TLS, and parity
decisions. This repository owns the Swift/.NET implementation, native test harnesses, and the
client-specific deep-linking behavior documented in [`.NET deep linking`](dotnet-deep-linking.md)
and the store billing behavior documented in [Native store billing](native-store-billing.md).
