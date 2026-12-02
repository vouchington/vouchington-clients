# Native transport and Keychain threat model

This proposal covers [#62](https://github.com/vouchington/vouchington-clients/issues/62) and
[#63](https://github.com/vouchington/vouchington-clients/issues/63). Keep normal server trust and
prompt-free access for existing app flows. Defer Swift API pinning and local-model user presence.
Reject Catalyst plist pinning, the obsolete Certificate Transparency switch, and user presence
for the App Attest identifier. Each recommendation is open for owner decision.

## Swift iOS and macOS ATS pinning

- **Protection.** Account traffic and session cookies need HTTPS with normal server trust. Pinning
  would also block an interceptor who presents a platform-trusted certificate for the API hostname
  with a different public key. Swift uses `URLSession`. Both bundles disallow arbitrary loads,
  allow local networking, and have a `localhost` HTTP exception without subdomains.
  Their ATS dictionaries have no `NSPinnedDomains`. The existing API client selects its leaf pin
  validator only when pins are configured for its base URL, and the default pin set is empty.
  [iOS plist](../../../swift-clients/apps/iOS/Info.plist#L51-L67) ·
  [macOS plist](../../../swift-clients/apps/macOS/Info.plist#L36-L52) ·
  [iOS generation](../../../swift-clients/apps/iOS/project.yml#L83-L90) ·
  [macOS generation](../../../swift-clients/apps/macOS/project.yml#L73-L80) ·
  [API session selection](../../../swift-clients/core/Sources/VouchaAPI/APIClient+Session.swift#L128-L146) ·
  [Default policy](../../../swift-clients/core/Sources/VouchaAPI/PublicKeyPinning.swift#L27-L32) ·
  [Trust and leaf validation](../../../swift-clients/core/Sources/VouchaAPI/PublicKeyPinningURLSessionDelegate.swift#L19-L48)
- **Hosts and rotation.** If required, start with the exact first-party API hosts `voucha.ai`
  and `staging.voucha.ai`, testing staging first. Exclude subdomains such as `images.voucha.ai`,
  localhost, custom development origins, user-configured model endpoints, and third-party traffic.
  Follow the shared edge-key rotation below. Before selecting `NSPinnedDomains` or the existing
  delegate, verify the intended coverage in a signed app. The delegate is scoped to `APIClient`.
  A plist rule can also affect other URL Loading System connections to the same host.
  [Configured API and image hosts](../../../swift-clients/core/Sources/VouchaCore/AppConfig.swift#L14-L39) ·
  [Host selection](../../../swift-clients/core/Sources/VouchaAPI/PublicKeyPinning.swift#L45-L64) ·
  [Apple identity pinning](https://developer.apple.com/news/?id=g9ejcf8y)
- **Availability and Keychain.** A mismatched edge key can block sign-in and API use until the edge
  serves a trusted pinned key or the user installs a corrected build. Pin validation uses public
  configuration and needs no Keychain access. The app separately wires cookie persistence and
  App Attest into the API client, including for automatic launch-time session restoration.
  [App wiring](../../../swift-clients/apps/shared-app/ViewModelFactory.swift#L67-L86) ·
  [Launch restoration](../../../swift-clients/apps/shared-app/RootView.swift#L111-L117)

**Recommendation — Defer.** Make pinning conditional on a threat that requires protection beyond
platform trust and on a demonstrated Cloudflare edge-key rotation and recovery plan.

## .NET Mac Catalyst ATS pinning

- **Protection.** The authenticated API needs HTTPS and normal hostname and chain validation.
  The Catalyst plist enables local networking and has no pin configuration. The app defaults to
  `https://voucha.ai` and explicitly constructs a `SocketsHttpHandler` for the API. Apple ATS plist
  rules apply to the URL Loading System, so `NSPinnedDomains` would leave that socket transport's
  trust decision unchanged. The API and separate member MCP socket transports both use the managed
  validator, which requires normal TLS validation to succeed and ships with an empty pin set.
  [Catalyst plist](../../../dotnet-clients/src/Voucha.Client.App/Platforms/MacCatalyst/Info.plist#L18-L24) ·
  [Packaged API origin](../../../dotnet-clients/src/Voucha.Client.App/Voucha.Client.App.csproj#L25-L33) ·
  [API transport](../../../dotnet-clients/src/Voucha.Client.App/MauiProgram.Auth.cs#L29-L90) ·
  [MCP transport](../../../dotnet-clients/src/Voucha.Client.App/Chat/MemberMcpHttpHandlerFactory.cs#L8-L26) ·
  [Managed policy](../../../dotnet-clients/src/Voucha.Client.Core/Api/PublicKeyPinningPolicy.cs#L7-L10) ·
  [TLS validation](../../../dotnet-clients/src/Voucha.Client.Core/Api/PublicKeyPinningPolicy.cs#L66-L88) ·
  [Apple ATS scope](https://developer.apple.com/documentation/security/preventing-insecure-network-connections)
- **Hosts and rotation.** If the same interception threat warrants managed pinning, scope it to
  `voucha.ai` and `staging.voucha.ai` with the exclusions and edge rotation below. The managed
  policy is shared app wiring, so verify that rollout scope on Catalyst and Windows before adding
  pins. An edge mismatch can block sign-in and normal API and member MCP traffic on affected builds.
  [Host and pin matching](../../../dotnet-clients/src/Voucha.Client.Core/Api/PublicKeyPinningPolicy.cs#L33-L64) ·
  [App targets](../../../dotnet-clients/src/Voucha.Client.App/Voucha.Client.App.csproj#L1-L4)
- **Keychain.** Pin validation needs no Keychain access. Session restore separately reads persisted
  cookies via MAUI `SecureStorage` without an app-level user-presence step. Keep that session
  behavior independent of the transport decision. [Cookie restoration](../../../dotnet-clients/src/Voucha.Client.Core/Auth/SessionCookieJar.cs#L32-L41) ·
  [SecureStorage adapter](../../../dotnet-clients/src/Voucha.Client.App/MauiSecureSessionCookiePersistence.cs#L15-L47)

**Recommendation — Reject** `NSPinnedDomains` for the Catalyst API finding. The managed validator
is the enforcement point if API pinning is approved later.

### Shared edge-key rotation if API pinning is approved

Operations would provision controlled Cloudflare edge keys for each exact API host, then ship the
current leaf Subject Public Key Info (SPKI) SHA-256 hash and a hash for a separate, deployable
backup key.
Verify the pins against the client-visible edge, including each key the edge may serve. An origin
certificate rotation is independent of the edge keys. Exercise the backup in staging and allow
client releases to reach users before serving a new key. Keep an overlapping valid pin while
replenishing the backup and retire the old pin in a later release. On failure, check for interception
or a bad rotation. Restore a valid edge certificate with a key those builds already trust when
safe. Otherwise distribute a signed corrective build through the app's release channel. Older builds
without a valid match stay locked out. Recovery must preserve normal trust and avoid user bypasses.
[Vouchington native TLS pinning runbook](https://github.com/vouchington/vouchington/blob/main/docs/runbooks/native-tls-pinning.md)

## Swift iOS and macOS Certificate Transparency

- **Protection and scope.** Publicly trusted TLS certificates need to satisfy Apple's Certificate
  Transparency (CT) policy, which makes certificate issuance auditable. Apple already enforces that
  policy for publicly trusted server certificates, including those used for `voucha.ai` and
  `staging.voucha.ai` under Apple system trust. The two ATS dictionaries omit
  `NSRequiresCertificateTransparency`. Apple marks this key obsolete. Local HTTP has no certificate
  to log. [iOS plist](../../../swift-clients/apps/iOS/Info.plist#L51-L67) ·
  [macOS plist](../../../swift-clients/apps/macOS/Info.plist#L36-L52) ·
  [Apple CT policy](https://support.apple.com/en-us/103214) ·
  [Apple plist key reference](https://developer.apple.com/documentation/bundleresources/information-property-list/nsrequirescertificatetransparency)
- **Rotation, availability and Keychain.** Validate each replacement public edge chain and its
  signed certificate timestamps against Apple's policy before cutover. If Apple rejects the new
  certificate, restore a still-valid compliant certificate or serve a compliant replacement.
  CT needs no app pin update or Keychain access. [Apple CT policy](https://support.apple.com/en-us/103214)

**Recommendation — Reject** the plist switch. Apple platform trust already supplies the applicable
enforcement. Test replacement certificates as part of edge rotation.

## Swift App Attest key identifier

- **Protection and scope.** Keep the identifier available across launches for this app install.
  The generic-password item holds the key ID. DeviceCheck uses the private key from the Secure
  Enclave. The query uses a service and account and accepts an optional access group. The add
  sets `kSecAttrAccessibleAfterFirstUnlockThisDeviceOnly` without `kSecAttrAccessControl`. The
  update changes only the value. The requested class allows access after the first unlock following
  a restart and keeps the item from migrating to another device. On macOS the query does not
  explicitly select the data protection Keychain, so confirm the effective store and flags in a
  signed app before changing access policy.
  [Keychain query and flags](../../../swift-clients/core/Sources/VouchaAuth/AppAttestKeyStore.swift#L58-L95) ·
  [Apple App Attest key storage](https://developer.apple.com/documentation/devicecheck/establishing-your-app-s-integrity) ·
  [Apple accessibility class](https://developer.apple.com/documentation/security/ksecattraccessibleafterfirstunlockthisdeviceonly) ·
  [Apple macOS Keychains](https://developer.apple.com/documentation/technotes/tn3137-on-mac-keychains)
- **Unattended use and recovery.** The shared store reads at construction and on a cache miss.
  Request signing can read it without a foreground gesture, including on startup requests. This
  requires prompt-free access. The traced callers establish no separate requirement for reads while
  the device is locked. A prompt in this path could delay requests or make the ID look missing,
  causing unsigned requests or fresh attestation. This item is install-scoped, with no TLS host or
  certificate rotation binding. The attestation service already clears stale IDs and can re-attest.
  [Startup wiring](../../../swift-clients/apps/shared-app/ViewModelFactory.swift#L67-L86) ·
  [Store reads](../../../swift-clients/core/Sources/VouchaAuth/AppAttestKeyStore.swift#L19-L36) ·
  [Signer behavior](../../../swift-clients/core/Sources/VouchaAuth/AppAttestRequestSigner.swift#L41-L73) ·
  [Re-attestation](../../../swift-clients/core/Sources/VouchaAuth/AppAttestationService.swift#L99-L122)

**Recommendation — Reject** user presence for the identifier. Its consumers need prompt-free reads,
and prompting for the identifier adds no protection to the private key itself.

## Swift local-model endpoint API key

- **Protection and scope.** This item contains a bearer secret for a user-selected OpenAI-compatible
  endpoint. Protect it at rest and limit reads to the endpoint's profile. The generic-password
  query uses a per-profile account and sets no explicit `kSecAttrAccessible`, `kSecAttrAccessControl`,
  access group, or macOS data protection selector. This proposal makes no assumption about an
  identical effective accessibility class across Apple platforms. API TLS pinning is independent.
  The key goes to the configured model endpoint as a bearer header. On cleartext HTTP the existing
  private-address check limits destinations and supplies no encryption. Rotate the credential at the
  model server and replace it in Settings. The model server operator owns any HTTPS certificate
  rotation. [Keychain read, update and add](../../../swift-clients/core/Sources/VouchaCore/KeychainLocalLLMSecretStore.swift#L16-L48) ·
  [Per-profile query](../../../swift-clients/core/Sources/VouchaCore/KeychainLocalLLMSecretStore.swift#L99-L119) ·
  [Settings update](../../../swift-clients/ui/Sources/VouchaFeatures/Settings/SettingsViewModel+LocalLLM.swift#L89-L115) ·
  [Bearer transport](../../../swift-clients/core/Sources/VouchaCore/OpenAICompatibleResponsesClient.swift#L99-L116) ·
  [HTTP destination check](../../../swift-clients/core/Sources/VouchaCore/LocalLLMConnectionPinning.swift#L66-L95)
- **Unattended use and recovery.** The traced paths need prompt-free reads during a chat turn,
  automatic title generation after a stream, and legacy migration. They establish no separate
  locked-device background requirement. User presence could protect the secret from someone using
  an already unlocked device. The current read returns `nil` for any Keychain failure, so a prompt
  cancellation can become a missing bearer header and fail generation on an endpoint that requires
  authentication. A gated design would need an explicit unlock flow, a distinction between missing
  and unavailable credentials, and a migration and key re-entry path. [Chat and title reads](../../../swift-clients/ui/Sources/VouchaFeatures/NativeParity/NativeChatTitleProvider+OpenAICompatible.swift#L49-L119) ·
  [Automatic title task](../../../swift-clients/ui/Sources/VouchaFeatures/NativeParity/NativeChatViewModel+StreamCallbacks.swift#L2-L15) ·
  [Legacy migration and read](../../../swift-clients/core/Sources/VouchaCore/LocalLLMSettings.swift#L119-L135) ·
  [Read failure handling](../../../swift-clients/core/Sources/VouchaCore/KeychainLocalLLMSecretStore.swift#L16-L27) ·
  [Apple user presence policy](https://developer.apple.com/documentation/security/restricting-keychain-item-accessibility)

**Recommendation — Defer.** Decide whether an unlocked-device threat warrants the prompts and
recovery design for the bearer secret while preserving automatic reads during a chat turn.
