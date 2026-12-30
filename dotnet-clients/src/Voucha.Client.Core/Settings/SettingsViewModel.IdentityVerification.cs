using System.Diagnostics.CodeAnalysis;
using System.Net;
using Voucha.Client.Core.Api;

namespace Voucha.Client.Core.Settings;

public sealed partial class SettingsViewModel
{
  private (string? AccountId, long Epoch)? verificationOwner;
  private bool resumingVerification;
  private bool verificationFailed;

  public bool IsIdentityVerificationPending => verificationOwner is not null &&
      verificationOwner == sessionStore?.Current.MemberBinding && Volatile.Read(ref settingsViewModelDisposed) == 0;
  public bool CanResumeIdentityVerification => IsIdentityVerificationPending && !resumingVerification;
  public bool IdentityVerificationFailed => IsIdentityVerificationPending && verificationFailed;

  private void ApplyIdentityVerification((string? AccountId, long Epoch)? member, Api.User identity)
  {
    if (member is not { AccountId: not null } owner || owner.AccountId != identity.Id ||
        identity.VerificationStatus != "identity_pending" || owner != sessionStore?.Current.MemberBinding) return;
    verificationOwner = owner;
    NotifyIdentityVerification();
  }

  public void RefreshVerificationOwner()
  {
    if (!IsIdentityVerificationPending) ClearIdentityVerification();
  }

  private void ClearIdentityVerification()
  {
    verificationOwner = null;
    verificationFailed = false;
    NotifyIdentityVerification();
  }

  private void NotifyIdentityVerification()
  {
    OnPropertyChanged(nameof(IsIdentityVerificationPending));
    OnPropertyChanged(nameof(CanResumeIdentityVerification));
    OnPropertyChanged(nameof(IdentityVerificationFailed));
  }

  [SuppressMessage("Design", "CA1031:Do not catch general exception types",
      Justification = "Browser and transport exceptions can contain private verification URLs. Only show the shared failure.")]
  public async Task ResumeIdentityVerificationAsync(
      Func<Uri, Task<bool>> open, CancellationToken cancellationToken = default)
  {
    ArgumentNullException.ThrowIfNull(open);
    if (!CanResumeIdentityVerification || verificationOwner is not { } owner) return;
    var generation = Volatile.Read(ref settingsLoadGeneration);
    bool IsCurrent() => IsCurrentSettingsLoad(generation) && owner == verificationOwner &&
        IsIdentityVerificationPending && !cancellationToken.IsCancellationRequested;
    resumingVerification = true;
    verificationFailed = false;
    NotifyIdentityVerification();
    try
    {
      if (!IsCurrent()) return;
      IdentityVerificationSessionResponse response;
      try
      {
        response = await settingsService.ResumeIdentityVerificationAsync(owner.Epoch, cancellationToken).ConfigureAwait(true);
      }
      catch (VouchaApiException ex) when (ex.StatusCode == HttpStatusCode.Conflict)
      {
        if (!IsCurrent()) return;
        // A full settings load would overwrite unsaved edits.
        var latest = await settingsService.FetchMyIdentityAsync(cancellationToken).ConfigureAwait(true);
        if (!IsCurrent()) return;
        if (latest.Identity.Id == owner.AccountId && latest.Identity.VerificationStatus != "identity_pending")
          ClearIdentityVerification();
        else
          verificationFailed = true;
        return;
      }
      if (!IsCurrent()) return;
      var url = response.Url;
      var opened = url is { IsAbsoluteUri: true, Scheme: "https", IsDefaultPort: true, UserInfo: "", IdnHost: "verify.stripe.com" } &&
          url.IsWellFormedOriginalString() && await open(url).ConfigureAwait(true);
      if (IsCurrent()) verificationFailed = !opened;
    }
    catch (Exception)
    {
      if (IsCurrent()) verificationFailed = true;
    }
    finally
    {
      resumingVerification = false;
      NotifyIdentityVerification();
    }
  }
}
