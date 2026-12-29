using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Auth;

public sealed partial class AuthViewModel
{
  private Action? cancelPasskeyOperation;
  private MfaChallenge? activeChallenge;

  private MfaChallenge? ActiveChallenge
  {
    get => activeChallenge;
    set
    {
      activeChallenge = value;
      CancelPasskeyMfa();
      OnPropertyChanged(nameof(ShowPasskey));
    }
  }

  public bool ShowPasskey => ActiveChallenge is null || authenticationService.SupportsPasskeyMfa;

  public void CancelPasskeyMfa() => cancelPasskeyOperation?.Invoke();

  public async Task SignInWithPasskeyAsync(CancellationToken cancellationToken = default)
  {
    await RunAsync(async () =>
    {
      if (ActiveChallenge is { } challenge)
      {
        await VerifyPasskeyAsync(challenge, cancellationToken).ConfigureAwait(true);
        return;
      }

      ActiveChallenge = await authenticationService
          .SignInWithPasskeyAsync(cancellationToken)
          .ConfigureAwait(true);
      StatusMessage = ActiveChallenge is null
          ? localization.Localize(UiMessageKey.NativeDotnetAuthSignedInWithPasskey)
          : localization.Localize(UiMessageKey.NativeDotnetAuthMfaCodeRequired);
    }).ConfigureAwait(true);
  }

  private async Task VerifyPasskeyAsync(MfaChallenge challenge, CancellationToken cancellationToken)
  {
    if (!ShowPasskey) return;
    using var operation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
    cancelPasskeyOperation = operation.Cancel;
    try
    {
      await authenticationService.VerifyMfaPasskeyAsync(challenge.LoginAttemptId, operation.Token)
          .ConfigureAwait(true);
      if (operation.IsCancellationRequested) return;
      ClearMfaChallenge();
      SetLocalizedStatusMessage(UiMessageKey.NativeDotnetAuthSignedInWithPasskey);
    }
    catch (OperationCanceledException)
    {
      // Dismissing the system prompt leaves the challenge available for another attempt.
    }
    catch (Exception error) when (error is HttpRequestException or
        InvalidOperationException or InvalidDataException or UnauthorizedAccessException or
        FormatException or System.Text.Json.JsonException or NotSupportedException or System.Runtime.InteropServices.COMException)
    {
      if (operation.IsCancellationRequested) return;
      if (error is VouchaApiException { ErrorCode: "LOGIN_ATTEMPT_EXPIRED" })
      {
        ClearMfaChallenge();
        SetLocalizedStatusMessage(UiMessageKey.SharedLoginAttemptExpired);
      }
      else
      {
        SetLocalizedStatusMessage(UiMessageKey.ExtractedAuthMfaStepUnableToVerifyPleaseTryAgainB7979b96);
      }
    }
    finally
    {
      cancelPasskeyOperation = null;
    }
  }
}
