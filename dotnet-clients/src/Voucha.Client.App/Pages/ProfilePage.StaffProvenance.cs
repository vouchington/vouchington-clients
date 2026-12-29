using System.Diagnostics.CodeAnalysis;

using Voucha.Client.Core.Auth;

namespace Voucha.Client.App.Pages;

public partial class ProfilePage
{
  private string? lastSessionUserId;

  private bool IsStaffViewer => sessionStore.Current.Identity?.Roles?.Any(role =>
      role is "administrator" or "moderator") == true;

  [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "MAUI session handlers must not throw.")]
  private async Task RefreshAfterSessionChangedAsync()
  {
    if (!sessionChangedSubscription.IsAttached) return;
    var isStaffViewer = IsStaffViewer;
    var gainedStaffAccess = isStaffViewer && !lastStaffViewer;
    lastStaffViewer = isStaffViewer;
    var identityChanged = RefreshViewerState();
    var isPublic = !string.IsNullOrWhiteSpace(idOrUsername);
    var reloadIdentity = identityChanged && (isPublic || sessionStore.Current.Identity is not null);
    if ((!gainedStaffAccess && !reloadIdentity) || (!hasLoaded && !isPublic)) return;
    try
    {
      if (string.IsNullOrWhiteSpace(idOrUsername)) await viewModel.LoadOwnAsync().ConfigureAwait(true);
      else await viewModel.LoadPublicScopeAsync(idOrUsername, hasLoaded ? viewModel.ProfileScope : initialScope).ConfigureAwait(true);
    }
    catch (Exception ex)
    {
      System.Diagnostics.Debug.WriteLine(ex);
    }
  }
  private bool RefreshViewerState()
  {
    var userId = sessionStore.Current.Identity?.Id;
    var changed = !string.Equals(lastSessionUserId, userId, StringComparison.Ordinal);
    lastSessionUserId = userId;
    viewModel.SetCurrentViewer(
        sessionStore.Current.Identity?.Id,
        sessionStore.Current.Identity?.Username,
        sessionStore.Current.CanCastPublicVotes(),
        sessionStore.Current.CanCreateEntityRelationVote(isUserTag: true),
        isStaffViewer: sessionStore.Current.Identity?.Roles?.Any(role =>
            role is "administrator" or "moderator") == true);
    return changed;
  }

}
