# Native transport and Keychain threat model

Apple clients rely on platform TLS trust for first-party API traffic. Startup and automatic
requests depend on prompt-free Keychain access. Additional hardening is deferred. Pinning adds
certificate rotation risk, and user-presence checks can interrupt automatic requests.

The hardening decisions are tracked in [#62](https://github.com/vouchington/vouchington-clients/issues/62)
and [#63](https://github.com/vouchington/vouchington-clients/issues/63).

## Swift iOS and macOS ATS pinning

Pinning can protect authenticated API traffic against a certificate misissued by a trusted
authority. It also couples sign-in availability to the edge keys shipped in existing app releases.
Revisit pinning when that added protection justifies the availability risk. Verify the coverage of
`NSPinnedDomains` and the `APIClient` pin validator in signed apps before choosing an enforcement
point. [Apple identity pinning](https://developer.apple.com/news/?id=g9ejcf8y) ·
[`APIClient+Session.swift`](../../../swift-clients/core/Sources/VouchaAPI/APIClient+Session.swift)

If adopted, scope pins to the exact first-party API hosts and prove rotation in staging. The
client-visible Cloudflare edge keys determine whether a connection succeeds. Keep a deployable
backup key that released clients already trust, verify certificate changes against those clients,
and preserve normal TLS trust during recovery. Custom origins and user-configured model endpoints
have their own operators and rotation schedules.
[Vouchington native TLS pinning runbook](https://github.com/vouchington/vouchington/blob/main/docs/runbooks/native-tls-pinning.md)

## .NET Mac Catalyst ATS pinning

Apple's App Transport Security policy applies to the URL Loading System. The Catalyst API uses
`SocketsHttpHandler`, so any pinning for that traffic belongs at the managed TLS validator.
Verify the impact on API and member MCP traffic on both Catalyst and Windows before enabling pins
in shared app wiring. Keep transport trust independent of prompt-free session restoration.
[Apple ATS scope](https://developer.apple.com/documentation/security/preventing-insecure-network-connections) ·
[`MauiProgram.Auth.cs`](../../../dotnet-clients/src/Voucha.Client.App/MauiProgram.Auth.cs) ·
[`MemberMcpHttpHandlerFactory`](../../../dotnet-clients/src/Voucha.Client.App/Chat/MemberMcpHttpHandlerFactory.cs) ·
[`PublicKeyPinningPolicy`](../../../dotnet-clients/src/Voucha.Client.Core/Api/PublicKeyPinningPolicy.cs)

## Swift iOS and macOS Certificate Transparency

Apple platform trust already enforces Certificate Transparency for publicly trusted TLS server
certificates. The obsolete plist switch adds no protection for that traffic. Validate the
client-visible replacement certificate chain and signed certificate timestamps before an edge
cutover to catch trust failures before they interrupt sign-in.
[Apple Certificate Transparency policy](https://support.apple.com/en-us/103214) ·
[`NSRequiresCertificateTransparency`](https://developer.apple.com/documentation/bundleresources/information-property-list/nsrequirescertificatetransparency)

## Swift App Attest key identifier

Keep reads prompt-free so startup and request signing can use the app installation's identifier
without a foreground gesture. Gating the identifier would delay signing while leaving protection
of the App Attest private key to the same Secure Enclave mechanism. Verify the effective Keychain
store and accessibility in a signed macOS app before changing access policy.
[Apple App Attest](https://developer.apple.com/documentation/devicecheck/establishing-your-app-s-integrity) ·
[Apple macOS Keychains](https://developer.apple.com/documentation/technotes/tn3137-on-mac-keychains) ·
[`AppAttestKeyStore`](../../../swift-clients/core/Sources/VouchaAuth/AppAttestKeyStore.swift) ·
[`AppAttestRequestSigner`](../../../swift-clients/core/Sources/VouchaAuth/AppAttestRequestSigner.swift)

## Swift local-model endpoint API key

The API key is a bearer secret scoped to a user-selected endpoint profile. User presence would
protect it from someone using an unlocked device, at the cost of interrupting chat and automatic
title generation. A gated design needs an explicit unlock flow that distinguishes a temporarily
unavailable key from a missing one, plus a migration and key re-entry path. Rotate the key with the
endpoint operator. Require HTTPS when confidentiality in transit is needed.
[Apple Keychain item accessibility](https://developer.apple.com/documentation/security/restricting-keychain-item-accessibility) ·
[`KeychainLocalLLMSecretStore`](../../../swift-clients/core/Sources/VouchaCore/KeychainLocalLLMSecretStore.swift) ·
[`NativeChatTitleProvider+OpenAICompatible.swift`](../../../swift-clients/ui/Sources/VouchaFeatures/NativeParity/NativeChatTitleProvider+OpenAICompatible.swift)
