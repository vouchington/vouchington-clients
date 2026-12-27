using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Settings;

public sealed partial class SignInMethodsViewModel
{
  private AccountChangeProof? verificationProof;

  public bool CanConfirmSetup => IsEnrolling && verificationProof is null;
  public bool CanEnterCode => verificationProof is not null;

  // An email or provider challenge can outlast the authenticator code. Ask for the code last.
  public async Task ConfirmSetupAsync()
  {
    if (!CanAct || !CanConfirmSetup) return;
    SetBusy(true);
    Status = null;
    Code = string.Empty;
    try
    {
      var sameSession = client.PinAccountSession();
      var proof = await client.ConfirmAuthenticatorVerificationAsync(lifetime.Token).ConfigureAwait(true);
      if (!IsCurrent() || !sameSession()) return;
      verificationProof = proof;
      NotifyVerification();
    }
    catch (OperationCanceledException ex) when (ex.InnerException is not TimeoutException)
    {
      if (IsCurrent()) Status = UiMessageKey.SharedReauthConfirmationCanceled;
    }
    catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or OperationCanceledException or IOException)
    {
      if (IsCurrent()) Status = UiMessageKey.SharedReauthConfirmationExpired;
    }
    finally
    {
      SetBusy(false);
    }
  }

  public async Task VerifyAsync()
  {
    if (!CanAct || setup is null || verificationProof is not { } proof) return;
    var entered = Code;
    Code = string.Empty;
    if (!TotpVerificationCode.IsValid(entered))
    {
      Status = UiMessageKey.ExtractedAuthMfaStepInvalidVerificationCode4ed23ad3;
      return;
    }

    SetBusy(true);
    Status = null;
    verificationProof = null;
    NotifyVerification();
    try
    {
      // A refused proof requires a new confirmation AND a new code. Never replay this request.
      var request = VouchaApiEndpoints.VerifyAuthenticatorSetup(setup.Authenticator.Id, entered, proof) with
      {
        ExpectedSessionEpoch = member.Epoch,
      };
      var result = await client.SendAsync<VerifiedAuthenticator>(request, lifetime.Token).ConfigureAwait(true);
      if (!IsCurrent()) return;
      ClearSetup();
      page.ReplaceItems([result.Authenticator, .. Methods]);
      Status = UiMessageKey.ExtractedMyTotpManagerAuthenticatorAddedSuccessfully960de9d4;
    }
    catch (OperationCanceledException ex) when (ex.InnerException is not TimeoutException)
    {
      if (IsCurrent()) Status = UiMessageKey.SharedReauthConfirmationExpired;
    }
    catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or OperationCanceledException or IOException)
    {
      if (IsCurrent())
        Status = AccountChangeFailureMessage.KeyFor(ex, AccountChangeContext.SignInMethodRemoval)
            ?? UiMessageKey.ExtractedMyTotpManagerFailedToVerifyCodeEff1b93c;
    }
    finally
    {
      SetBusy(false);
    }
  }

  private void NotifyVerification()
  {
    OnPropertyChanged(nameof(CanConfirmSetup));
    OnPropertyChanged(nameof(CanEnterCode));
  }
}
