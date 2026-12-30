using System.Net;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Auth;

public sealed partial class AuthViewModel
{
  private readonly TimeProvider clock;
  private DateTimeOffset? mfaRetryAt;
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
      if (!ReferenceEquals(ActiveChallenge, challenge)) return;
      ClearMfaChallenge();
      SetLocalizedStatusMessage(UiMessageKey.NativeDotnetAuthSignedInWithPasskey);
    }
    catch (OperationCanceledException error)
    {
      // A timed-out HTTP request needs retry guidance. Dismissing the system prompt stays silent.
      if (!operation.IsCancellationRequested && error.InnerException is TimeoutException)
        SetLocalizedStatusMessage(UiMessageKey.ExtractedAuthLoginFormUnableToConnectPleaseTryAgainA2f03233);
    }
    catch (Exception error) when (error is HttpRequestException or IOException or TimeoutException or
        InvalidOperationException or InvalidDataException or UnauthorizedAccessException or
        FormatException or System.Text.Json.JsonException or NotSupportedException or System.Runtime.InteropServices.COMException)
    {
      if (operation.IsCancellationRequested) return;
      if (error is VouchaApiException { StatusCode: HttpStatusCode.TooManyRequests } limited)
      {
        ShowMfaRetry(limited);
      }
      else if (error is VouchaApiException { ErrorCode: "LOGIN_ATTEMPT_EXPIRED" })
      {
        ClearMfaChallenge();
        SetLocalizedStatusMessage(UiMessageKey.SharedLoginAttemptExpired);
      }
      else
      {
        SetLocalizedStatusMessage(error switch
        {
          HttpRequestException { StatusCode: >= HttpStatusCode.InternalServerError } =>
              UiMessageKey.ExtractedCommunitiesPersonalEvalsUnavailable,
          HttpRequestException { StatusCode: null or HttpStatusCode.RequestTimeout } or TimeoutException or IOException =>
              UiMessageKey.ExtractedAuthLoginFormUnableToConnectPleaseTryAgainA2f03233,
          _ => UiMessageKey.ExtractedAuthMfaStepUnableToVerifyPleaseTryAgainB7979b96,
        });
      }
    }
    finally
    {
      cancelPasskeyOperation = null;
    }
  }

  private void ShowMfaRetry(VouchaApiException error)
  {
    var now = clock.GetUtcNow();
    var deadline = error.RetryAfter is { } delay && delay > TimeSpan.Zero && delay <= DateTimeOffset.MaxValue - now
        ? now + delay : error.RetryAfterDate;
    mfaRetryAt = deadline is { } retry && retry > now ? TimeZoneInfo.ConvertTime(retry, clock.LocalTimeZone) : null;
    SetLocalizedStatusMessage(UiMessageKey.SharedRateLimitRetryLater);
  }

  private string ResolveStatusMessage(UiText text)
  {
    var message = localization.Resolve(text);
    return text.Key == UiMessageKey.SharedRateLimitRetryLater && mfaRetryAt is { } retryAt
        ? message + " " + retryAt.ToString("G", localization.Culture)
        : message;
  }
}
