# Android integrity and sign-in

Android sign-in and challenged mutations still require the existing provider challenge.
[Cloudflare's mobile integration](https://developers.cloudflare.com/turnstile/get-started/mobile-implementation/)
uses a WebView. Only the widget runs there. The app handles email, codes and account state
in native controls. A Play verdict alone cannot establish who signed in or satisfy a
server request for a Turnstile token.

[Play Integrity #79](https://github.com/vouchington/vouchington-clients/issues/79) tracks
client and verifier agreement. [Challenge replacement #370](https://github.com/vouchington/vouchington-clients/issues/370)
requires separate approval. No Android integrity exchange is enabled by this document.

## What the app must preserve

| Context                                                                                                                | What owns the pending action                                | When to discard a result                                                                                                |
| ---------------------------------------------------------------------------------------------------------------------- | ----------------------------------------------------------- | ----------------------------------------------------------------------------------------------------------------------- |
| [Email sign-in](../../../swift-clients/apps/android/Sources/VouchaAndroid/AndroidAccount+Authentication.swift)         | The current attempt before there is a signed-in user        | A replacement challenge, cancellation, departure or a different sign-in attempt                                         |
| [Signed-in mutation](../../../swift-clients/apps/android/Sources/VouchaAndroid/AndroidAccount+MutationChallenge.swift) | The account and pending challenge that requested the action | A cancelled request, different challenge, sign-out or replacement session, including a new session for the same account |

A successful check applies only to its originating action. It cannot complete OTP, MFA or
fresh identity confirmation. Keep provider tokens out of logs, analytics, crash reports and
persistent preferences. Discard outstanding work when the app changes API origin.

## Verifier requirements for review

Vouchington owns verification and the decision to accept, challenge or deny each action.
Android can report capability and request provider evidence. A platform header, a locally
decoded token or a successful SDK call cannot establish a verified result.

For [standard Play Integrity requests](https://developer.android.com/google/play/integrity/standard),
the client supplies a request hash. Classic requests instead use a nonce. The producer must
specify a single supported mode and how the verifier reconstructs the binding. Keep email
addresses, cookies and codes out of provider-visible inputs.

- Bind the check to a server-issued, expiring attempt and the intended action. Before sign-in,
  use the pending login context. After sign-in, include the authenticated session in the
  server-side decision. A change of account, session or operation invalidates the result.
- Have the backend obtain the [verified verdict](https://developer.android.com/google/play/integrity/verdicts)
  from Google. Compare request details, freshness, package and signing identity with trusted
  configuration. The verifier must define which app recognition, licensing and device results
  the distribution channel accepts. Release signing and local debug builds need separate evidence.
- Consume an accepted attempt once. Define how a client can learn the outcome of an interrupted
  submission without repeating a mutation. Provider replay protection does not resolve whether
  the application already committed the operation.

## Failure behavior

| Observation                                                           | Required behavior                                                                                                      |
| --------------------------------------------------------------------- | ---------------------------------------------------------------------------------------------------------------------- |
| Unsupported device, missing Play services or no negotiated capability | Keep the current challenge policy. Report unavailable capability separately from a negative verdict.                   |
| Provider timeout, quota failure or an unevaluated verdict             | Record no success. Keep the existing challenge requirement and let the server decide whether to offer another attempt. |
| Rejected, expired, mismatched or repeated evidence                    | Discard it. Never convert a server denial to success or silently resubmit the protected action.                        |
| User cancels, leaves or switches accounts                             | Clear pending state. A late completion cannot resume the old request or change the new account's UI.                   |

The producer must publish the capability, binding, expiry, replay and error semantics through
[the shared contract](../../contracts.md) before the client can implement them. The provider's
field names do not define Vouchington request fields.

## Evidence for approval

- **Producer** — Exercise fresh, stale, repeated and mismatched attempts, concurrent submissions
  and unavailable verification. Check that a denied attempt cannot create a session or commit a
  mutation. Include the expected response and permitted recovery in each shared fixture.
- **Client** — Drive the fixtures through sign-in and challenged mutations. Cover cancellation,
  callback after sign-out, same-account sign-in again, process restart and older servers. Verify
  that the current challenge remains usable and secrets stay out of diagnostics.
- **Release** — Compare a Play-distributed build signed with the intended key against an
  unsupported installation. Record the distribution track, version, capability, server decision
  and visible recovery without copying tokens. A hosted debug APK cannot establish this result.
  See [Android release gates](https://github.com/vouchington/vouchington-clients/issues/67).
