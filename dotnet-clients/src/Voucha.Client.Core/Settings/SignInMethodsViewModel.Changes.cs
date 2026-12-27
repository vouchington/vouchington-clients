using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Settings;

public sealed partial class SignInMethodsViewModel
{
  private AuthenticatorSetup? setup;
  private string code = string.Empty;
  private string name = string.Empty;

  public string Name { get => name; set => SetProperty(ref name, value); }
  public string Code { get => code; set => SetProperty(ref code, value); }
  public string? Secret => setup?.Secret;
  public bool IsEnrolling => setup is not null;
  public bool CanStartSetup => !Passkeys && !IsEnrolling;

  public Task StartSetupAsync()
  {
    if (!CanAct || !CanStartSetup) return Task.CompletedTask;
    return ChangeAsync(
        VouchaApiEndpoints.StartAuthenticatorSetup(string.IsNullOrWhiteSpace(Name) ? null : Name.Trim()),
        client.SendAsync<AuthenticatorSetup>, result =>
        {
          setup = result;
          NotifySetup();
        }, UiMessageKey.ExtractedMyTotpManagerFailedToStartSetup7f474813);
  }

  public Task VerifyAsync()
  {
    if (!CanAct || setup is null) return Task.CompletedTask;
    var entered = Code;
    Code = string.Empty;
    if (!TotpVerificationCode.IsValid(entered))
    {
      Status = UiMessageKey.ExtractedAuthMfaStepInvalidVerificationCode4ed23ad3;
      return Task.CompletedTask;
    }

    return ChangeAsync(
        VouchaApiEndpoints.VerifyAuthenticatorSetup(setup.Authenticator.Id, entered),
        client.SendAsync<VerifiedAuthenticator>, result =>
        {
          ClearSetup();
          page.ReplaceItems([result.Authenticator, .. Methods]);
          Status = UiMessageKey.ExtractedMyTotpManagerAuthenticatorAddedSuccessfully960de9d4;
        }, UiMessageKey.ExtractedMyTotpManagerFailedToVerifyCodeEff1b93c);
  }

  public Task RemoveAsync(SignInMethod method)
  {
    ArgumentNullException.ThrowIfNull(method);
    if (!CanAct || !Methods.Contains(method)) return Task.CompletedTask;
    return ChangeAsync(VouchaApiEndpoints.RemoveSignInMethod(Passkeys, method.Id),
        async (request, token) =>
        {
          await client.SendAsync(request, token).ConfigureAwait(true);
          return method;
        }, row =>
        {
          page.Remove(item => item.Id == row.Id);
          Status = Passkeys ? UiMessageKey.ExtractedMyPasskeyManagerPasskeyRemoved11097d9d
              : UiMessageKey.ExtractedMyTotpManagerAuthenticatorRemoved151cad93;
        }, Passkeys ? UiMessageKey.ExtractedMyPasskeyManagerFailedToRemovePasskey5c94cb38
            : UiMessageKey.ExtractedMyTotpManagerFailedToRemoveAuthenticator07cfc08f);
  }

  private async Task ChangeAsync<T>(ApiRequest request, Func<ApiRequest, CancellationToken, Task<T>> send,
      Action<T> apply, UiMessageKey failure) where T : class
  {
    SetBusy(true);
    Status = null;
    try
    {
      var sameSession = client.PinAccountSession();
      var bound = request with
      {
        BindConfirmedSession = () => sameSession() && IsCurrent() ? member.Epoch : throw new AccountChangeNotSentException(),
      };
      var result = await ConfirmedAccountChange.SendAsync(sameSession, IsCurrent,
          () => send(bound, lifetime.Token)).ConfigureAwait(true);
      if (!IsCurrent() || !sameSession()) return;
      if (result is null) Status = UiMessageKey.SharedReauthConfirmationCanceled;
      else apply(result);
    }
    catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or OperationCanceledException or IOException)
    {
      if (IsCurrent())
        Status = AccountChangeFailureMessage.KeyFor(ex, AccountChangeContext.SignInMethodRemoval) ?? failure;
    }
    finally
    {
      SetBusy(false);
    }
  }

  public void CancelSetup()
  {
    if (!CanAct) return;
    ClearSetup();
    Status = null;
  }

  private void ClearSetup()
  {
    setup = null;
    Name = string.Empty;
    Code = string.Empty;
    NotifySetup();
  }

  private void NotifySetup()
  {
    OnPropertyChanged(nameof(Secret));
    OnPropertyChanged(nameof(IsEnrolling));
    OnPropertyChanged(nameof(CanStartSetup));
  }
}
