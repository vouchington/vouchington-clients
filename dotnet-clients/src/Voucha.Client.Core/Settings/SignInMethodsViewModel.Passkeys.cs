using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Settings;

public sealed partial class SignInMethodsViewModel
{
  public async Task AddPasskeyAsync(Func<PasskeyRegistrationOptions, CancellationToken, Task<JsonElement>> register)
  {
    ArgumentNullException.ThrowIfNull(register);
    if (!Passkeys || !CanAct) return;
    var token = lifetime.Token;
    var label = string.IsNullOrWhiteSpace(Name) ? null : Name.Trim();
    if (label is { Length: > 100 })
    {
      Status = UiMessageKey.ExtractedMyPasskeyManagerFailedToAddPasskeyAe611a4c;
      return;
    }
    var sameSession = client.PinAccountSession();
    var cancellation = UiMessageKey.SharedReauthConfirmationCanceled;
    SetBusy(true);
    Status = null;
    try
    {
      var proof = await client.ConfirmPasskeyRegistrationAsync(token).ConfigureAwait(true);
      if (!IsCurrent() || !sameSession()) return;
      var options = VouchaApiEndpoints.PasskeyRegistrationOptions() with { ExpectedSessionEpoch = member.Epoch };
      var challenge = await client.SendAsync<PasskeyRegistrationOptionsResponse>(options, token).ConfigureAwait(true);
      if (!IsCurrent() || !sameSession()) return;
      cancellation = UiMessageKey.ExtractedMyPasskeyManagerPasskeyRegistrationWasCancelled230bcff5;
      var credential = await register(challenge.Options, token).ConfigureAwait(true);
      if (!IsCurrent() || !sameSession()) return;

      // The credential and proof are single-use. A refusal requires an explicit new ceremony.
      cancellation = UiMessageKey.SharedReauthConfirmationExpired;
      var request = VouchaApiEndpoints.VerifyPasskeyRegistration(label, credential, proof) with
      {
        ExpectedSessionEpoch = member.Epoch,
      };
      cancellation = UiMessageKey.ExtractedMyPasskeyManagerFailedToAddPasskeyAe611a4c;
      var result = await client.SendAsync<VerifiedPasskey>(request, token).ConfigureAwait(true);
      // Verification may refresh cookies. The member ID and epoch still guard the saved result.
      if (!IsCurrent()) return;
      Name = string.Empty;
      page.ReplaceItems([result.Passkey, .. Methods]);
      Status = UiMessageKey.ExtractedMyPasskeyManagerPasskeyAddedSuccessfully6cfc7389;
    }
    catch (OperationCanceledException ex) when (ex.InnerException is not TimeoutException)
    {
      if (IsCurrent() && sameSession()) Status = cancellation;
    }
    catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or OperationCanceledException or IOException or JsonException)
    {
      if (IsCurrent() && sameSession())
        Status = ex switch
        {
          VouchaApiException { IsMfaReauthRequired: true } => UiMessageKey.SharedReauthConfirmationExpired,
          VouchaApiException { ErrorCode: "PASSKEY_LIMIT_REACHED" } => UiMessageKey.SettingsPasskeyLimit,
          _ => UiMessageKey.ExtractedMyPasskeyManagerFailedToAddPasskeyAe611a4c,
        };
    }
    finally
    {
      SetBusy(false);
    }
  }
}
