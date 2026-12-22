using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Auth;

public sealed partial class FreshAccountConfirmationViewModel
{
  // Re-authentication has one code per session, not per address.
  private const string SessionAddress = "";

  public int ResendSecondsRemaining => resend.RemainingSeconds(SessionAddress);
  public bool CanRequestEmail => !IsBusy && ResendSecondsRemaining == 0;
  public string ResendEmailLabel => ResendSecondsRemaining is > 0 and var seconds
      ? localization.Format(UiMessageKey.ExtractedEmailCodeResendResendIn, ("seconds", seconds))
      : localization.Localize(UiMessageKey.ExtractedMfaReauthDialogVerificationPanesResend1f948437);
  public bool IsEmailRecentlySent => resend.IsRecentlySent(SessionAddress);
  public string? EmailNotice => IsEmailRecentlySent
      ? localization.Localize(UiMessageKey.ExtractedEmailCodeResendRecentlySent)
      : null;

  public Task SendEmailAsync() => RunAsync(async () =>
  {
    if (!CanEmail || !IsEmailMode) throw new InvalidOperationException();
    if (ResendSecondsRemaining > 0) return;
    var result = await service.RequestEmailAsync(cancellation.Token).ConfigureAwait(true);
    EnsureCurrent();
    resend.Record(result, SessionAddress);
    HasSentEmail = true;
    NotifyResendChanged();
  });

  private void NotifyResendChanged()
  {
    OnPropertyChanged(nameof(ResendSecondsRemaining));
    OnPropertyChanged(nameof(CanRequestEmail));
    OnPropertyChanged(nameof(ResendEmailLabel));
    OnPropertyChanged(nameof(IsEmailRecentlySent));
    OnPropertyChanged(nameof(EmailNotice));
  }
}
