namespace Voucha.Client.Core.Auth;

using Voucha.Client.Core.Localization;

public sealed partial class AuthViewModel
{
  private readonly EmailCodeResendCountdown resend;
  private bool hasRequestedEmailOtp;
  private bool isSendingEmailOtp;

  public bool HasRequestedEmailOtp => hasRequestedEmailOtp;

  public bool CanResendEmailOtp => hasRequestedEmailOtp;

  /// <summary>Seconds until the current email address may be sent another code.</summary>
  public int ResendSecondsRemaining => resend.RemainingSeconds(Email);

  public bool CanSendEmailOtp => !isSendingEmailOtp && !IsLoading && ResendSecondsRemaining == 0;

  public string ResendEmailOtpLabel => ResendSecondsRemaining is > 0 and var seconds
      ? localization.Format(UiMessageKey.ExtractedEmailCodeResendResendIn, ("seconds", seconds))
      : localization.Localize(UiMessageKey.NativeDotnetAuthResendCode);

  /// <summary>
  /// Runs one send, including its bot check, so a second tap cannot start another. The token is
  /// single-use and is cleared afterwards.
  /// </summary>
  public async Task RequestEmailOtpWithChallengeAsync(
      Func<Task<string>> getTurnstileToken, CancellationToken cancellationToken = default)
  {
    ArgumentNullException.ThrowIfNull(getTurnstileToken);
    if (!CanSendEmailOtp) return;
    SetSendingEmailOtp(true);
    try
    {
      TurnstileToken = await getTurnstileToken().ConfigureAwait(true);
      await RequestEmailOtpAsync(cancellationToken).ConfigureAwait(true);
    }
    finally
    {
      TurnstileToken = "";
      SetSendingEmailOtp(false);
    }
  }

  public async Task RequestEmailOtpAsync(CancellationToken cancellationToken = default)
  {
    if (ResendSecondsRemaining > 0) return;
    await RunAsync(async () =>
    {
      var address = Email;
      var result = await authenticationService
          .RequestEmailOtpAsync(address, TurnstileToken, UiLocale, cancellationToken)
          .ConfigureAwait(true);
      resend.Record(result, address);
      MarkEmailOtpRequested(result.RecentlySent);
      NotifyResendChanged();
    }).ConfigureAwait(true);
  }

  /// <summary>Stops redrawing the countdown while the screen is away; the deadline stays.</summary>
  public void StopResendCountdown() => resend.Suspend();

  public void ResumeResendCountdown()
  {
    resend.Resume();
    NotifyResendChanged();
  }

  public void ApplyEmailOtpPrefill(string? email, string? code)
  {
    Email = email ?? "";
    Code = code ?? "";
  }

  public async Task VerifyEmailOtpAsync(CancellationToken cancellationToken = default)
  {
    if (!EmailVerificationCode.IsValid(Code))
    {
      SetLocalizedStatusMessage(UiMessageKey.NativeDotnetAuthOneTimeCode);
      return;
    }
    await RunAsync(async () =>
    {
      ActiveChallenge = await authenticationService
          .VerifyEmailOtpAsync(Email, Code, cancellationToken)
          .ConfigureAwait(true);
      StatusMessage = ActiveChallenge is null
          ? localization.Localize(UiMessageKey.NativeDotnetCsharpSignedIn)
          : localization.Localize(UiMessageKey.NativeDotnetAuthMfaCodeRequired);
      OnPropertyChanged(nameof(SessionLabel));
    }).ConfigureAwait(true);
  }

  private void SetSendingEmailOtp(bool value)
  {
    isSendingEmailOtp = value;
    OnPropertyChanged(nameof(CanSendEmailOtp));
  }

  private void OnEmailChanged()
  {
    // The "already sent" notice belongs to one address.
    if (localizedStatusMessage == UiText.Localized(UiMessageKey.ExtractedEmailCodeResendRecentlySent) &&
        !resend.IsRecentlySent(Email))
    {
      ClearStatusMessage();
    }
    NotifyResendChanged();
  }

  private void NotifyResendChanged()
  {
    OnPropertyChanged(nameof(ResendSecondsRemaining));
    OnPropertyChanged(nameof(CanSendEmailOtp));
    OnPropertyChanged(nameof(ResendEmailOtpLabel));
  }

  private void MarkEmailOtpRequested(bool recentlySent)
  {
    var wasRequested = hasRequestedEmailOtp;
    hasRequestedEmailOtp = true;
    OnPropertyChanged(nameof(HasRequestedEmailOtp));
    OnPropertyChanged(nameof(CanResendEmailOtp));
    // The address can change while the send is pending; the notice belongs to the one it was sent to.
    if (recentlySent && !resend.IsRecentlySent(Email)) return;
    SetLocalizedStatusMessage(recentlySent
        ? UiMessageKey.ExtractedEmailCodeResendRecentlySent
        : wasRequested
            ? UiMessageKey.NativeDotnetAuthEmailCodeResent
            : UiMessageKey.NativeDotnetAuthEmailCodeRequested);
  }
}
