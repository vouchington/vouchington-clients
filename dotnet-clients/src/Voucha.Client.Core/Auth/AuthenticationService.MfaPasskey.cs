using Voucha.Client.Core.Api;

namespace Voucha.Client.Core.Auth;

public sealed partial class AuthenticationService
{
  internal bool SupportsPasskeyMfa => passkeyAssertionProvider.SupportsMfa;

  internal async Task VerifyMfaPasskeyAsync(string attempt, CancellationToken cancellationToken)
  {
    if (!SupportsPasskeyMfa || sessionStore.Current.IsAuthenticated)
      throw new InvalidOperationException();

    var options = (await client.SendAsync<MfaPasskeyOptionsResponse>(
        VouchaApiEndpoints.MfaPasskeyOptions(attempt), cancellationToken).ConfigureAwait(true)).Options;
    if (options is null || string.IsNullOrWhiteSpace(options.Challenge) ||
        options.RpId != client.ApiOrigin.IdnHost || options.AllowCredentials is not { Count: > 0 } ||
        options.AllowCredentials.Any(item => item is null || item.Type != "public-key" ||
            string.IsNullOrWhiteSpace(item.Id))) throw new InvalidDataException();

    cancellationToken.ThrowIfCancellationRequested();
    var assertion = await passkeyAssertionProvider.GetAssertionAsync(new PasskeyAuthenticationOptions(
        options.Challenge, options.RpId, options.UserVerification,
        options.AllowCredentials.Select(item => new PasskeyCredentialDescriptor(item.Id)).ToArray()),
        cancellationToken).ConfigureAwait(false);
    cancellationToken.ThrowIfCancellationRequested();
    if (sessionStore.Current.IsAuthenticated) throw new OperationCanceledException(cancellationToken);

    // After submission the server may have installed a session. Finish reconciling it even if the page closes.
    var verified = await client.SendAsync<MfaPasskeyVerifiedResponse>(
        VouchaApiEndpoints.VerifyMfaPasskey(attempt, assertion), CancellationToken.None).ConfigureAwait(false);
    var id = verified.RequireMemberId();
    await CompleteSuccessfulAuthenticationAsync(
        "Passkey verification did not establish the expected identity.", CancellationToken.None, id)
        .ConfigureAwait(false);
  }
}
