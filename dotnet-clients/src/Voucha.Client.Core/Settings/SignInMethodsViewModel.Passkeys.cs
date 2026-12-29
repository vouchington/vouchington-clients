using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Settings;

public sealed partial class SignInMethodsViewModel
{
  private AccountChangeProof? unusedRegistration;

  public async Task AddPasskeyAsync(Func<PasskeyRegistrationOptions, CancellationToken, Task<JsonElement>> register)
  {
    ArgumentNullException.ThrowIfNull(register);
    if (!CanAddPasskey || recovery is null || recoveryKey is null) return;
    var token = lifetime.Token;
    var label = string.IsNullOrWhiteSpace(Name) ? null : Name.Trim();
    if (label is { Length: > 100 })
    {
      Status = UiMessageKey.ExtractedMyPasskeyManagerFailedToAddPasskeyAe611a4c;
      return;
    }
    var sameSession = client.PinAccountSession();
    var cancellation = UiMessageKey.SharedReauthConfirmationCanceled;
    string? attempt = null;
    var completed = false;
    var refused = false;
    var limitReached = false;
    var verifying = false;
    SetBusy(true);
    Status = null;
    try
    {
      if (await CheckRegistrationAsync().ConfigureAwait(true) || !IsCurrent() || !sameSession()) return;
      var pending = unusedRegistration;
      unusedRegistration = null;
      var proof = pending is { CanResumeRegistration: true }
          ? pending : await client.ConfirmPasskeyRegistrationAsync(token).ConfigureAwait(true);
      if (!IsCurrent() || !sameSession()) return;
      var options = VouchaApiEndpoints.PasskeyRegistrationOptions() with { ExpectedSessionEpoch = member.Epoch };
      var challenge = await client.SendAsync<PasskeyRegistrationOptionsResponse>(options, token).ConfigureAwait(true);
      if (!IsCurrent() || !sameSession()) return;
      if (proof.RegistrationExpired)
      {
        Status = UiMessageKey.SharedReauthConfirmationExpired;
        return;
      }
      cancellation = UiMessageKey.ExtractedMyPasskeyManagerPasskeyRegistrationWasCancelled230bcff5;
      // Write before calling the authenticator. The app could be terminated before it returns.
      try { attempt = recovery.Begin(recoveryKey); }
      catch (Exception error) when (IsStorageFailure(error))
      {
        CheckFailed();
        return;
      }
      if (!IsCurrent() || !sameSession()) return;
      JsonElement credential;
      try { credential = await register(challenge.Options, token).ConfigureAwait(true); }
      catch (OperationCanceledException) when (!token.IsCancellationRequested)
      {
        if (IsCurrent() && sameSession() && proof.CanResumeRegistration) unusedRegistration = proof;
        completed = true; // Explicit cancellation before creation, not page or session loss.
        throw;
      }
      if (!IsCurrent() || !sameSession()) return;

      // The credential and proof are single-use. A refusal requires an explicit new ceremony.
      cancellation = UiMessageKey.SharedReauthConfirmationExpired;
      if (proof.RegistrationExpired) throw new OperationCanceledException();
      var request = VouchaApiEndpoints.VerifyPasskeyRegistration(label, credential, proof) with
      {
        ExpectedSessionEpoch = member.Epoch,
      };
      cancellation = UiMessageKey.ExtractedMyPasskeyManagerFailedToAddPasskeyAe611a4c;
      verifying = true;
      var result = await client.SendAsync<VerifiedPasskey>(request, token).ConfigureAwait(true);
      // Verification may refresh cookies. The member ID and epoch still guard the saved result.
      if (!IsCurrent()) return;
      if (string.IsNullOrWhiteSpace(result?.Passkey?.Id)) throw new JsonException();
      Name = string.Empty;
      page.ReplaceItems([result.Passkey, .. Methods]);
      Status = UiMessageKey.ExtractedMyPasskeyManagerPasskeyAddedSuccessfully6cfc7389;
      completed = IsCurrent();
    }
    catch (OperationCanceledException ex) when (ex.InnerException is not TimeoutException)
    {
      if (IsCurrent() && sameSession()) Status = cancellation;
    }
    catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or OperationCanceledException or IOException or JsonException)
    {
      refused = verifying && ex is VouchaApiException
      {
        StatusCode: >= (System.Net.HttpStatusCode)400 and < (System.Net.HttpStatusCode)500
          and not System.Net.HttpStatusCode.RequestTimeout
      };
      limitReached = refused && ex is VouchaApiException { ErrorCode: "PASSKEY_LIMIT_REACHED" };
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
      if (attempt is not null)
      {
        try
        {
          if (!recovery.End(recoveryKey, attempt, completed, refused, limitReached)) CheckFailed();
          else if (!completed && IsCurrent()) await CheckRegistrationAsync().ConfigureAwait(true);
        }
        catch (Exception error) when (IsStorageFailure(error)) { CheckFailed(); }
      }
      SetBusy(false);
    }
  }
}
