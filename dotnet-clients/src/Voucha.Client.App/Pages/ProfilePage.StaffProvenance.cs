using System.Diagnostics.CodeAnalysis;

using Microsoft.Extensions.DependencyInjection;
using Voucha.Client.Core.Analytics;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Profiles;
using Voucha.Client.Core.Support;

namespace Voucha.Client.App.Pages;

public partial class ProfilePage
{
  private string? lastSessionUserId;

  private readonly VisibleEntityVisit viewedProfile = new();
  private int profilePageRevision;
  private bool lastAdministrator;
  private bool IsAdministrator =>
      sessionStore.Current.Identity?.Roles?.Contains("administrator", StringComparer.OrdinalIgnoreCase) == true;

  private async void OnRefreshClicked(object? sender, EventArgs e)
  {
    if (string.IsNullOrWhiteSpace(idOrUsername)) await viewModel.RefreshAsync().ConfigureAwait(true);
    else await LoadPublicProfileAsync().ConfigureAwait(true);
  }

  private async Task LoadPublicProfileAsync()
  {
    if (string.IsNullOrWhiteSpace(idOrUsername)) return;
    var revision = ++profilePageRevision;
    var visit = viewedProfile.Prepare(sessionStore, serviceProvider?.GetService<IProductSurfaceAnalytics>(), EntityPage.User);
    await viewModel.LoadPublicScopeAsync(idOrUsername, hasLoaded ? viewModel.ProfileScope : initialScope).ConfigureAwait(true);
    if (revision != profilePageRevision || viewModel.State != LoadState.Loaded) return;
    RecordProfileVisit(visit);
    await viewModel.LoadAdminLandingPagesAsync(viewModel.User?.Id ?? string.Empty, IsAdministrator).ConfigureAwait(true);
  }

  private void RecordProfileVisit(Action<string>? visit)
  {
    if (visit is not null && sessionChangedSubscription.IsAttached && viewModel.ProfileScope.IsOverview
        && viewModel.User?.Id is { } id)
    {
      visit(id);
    }
  }

  private async Task SelectProfileScopeAsync(ProfileScopeTabRow row)
  {
    var revision = profilePageRevision;
    var visit = !string.IsNullOrWhiteSpace(idOrUsername) && !viewModel.ProfileScope.IsOverview
        ? viewedProfile.Prepare(sessionStore, serviceProvider?.GetService<IProductSurfaceAnalytics>(), EntityPage.User) : null;
    await viewModel.SelectScopeAsync(row.Collection).ConfigureAwait(true);
    if (revision == profilePageRevision && viewModel.State == LoadState.Loaded && viewModel.CollectionErrorMessage is null)
      RecordProfileVisit(visit);
  }

  private bool IsStaffViewer => sessionStore.Current.Identity?.Roles?.Any(role =>
      role is "administrator" or "moderator") == true;

  [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "MAUI session handlers must not throw.")]
  private async Task RefreshAfterSessionChangedAsync()
  {
    if (!sessionChangedSubscription.IsAttached) return;
    var isStaffViewer = IsStaffViewer;
    var refreshStaffContent = isStaffViewer != lastStaffViewer && (isStaffViewer || viewModel.IsSharesScope);
    lastStaffViewer = isStaffViewer;
    var gainedAdministrator = IsAdministrator && !lastAdministrator;
    var identityChanged = RefreshViewerState();
    var isPublic = !string.IsNullOrWhiteSpace(idOrUsername);
    var reloadIdentity = identityChanged && (isPublic || sessionStore.Current.Identity is not null);
    if ((!refreshStaffContent && !gainedAdministrator && !reloadIdentity) || (!hasLoaded && !isPublic)) return;
    try
    {
      if (string.IsNullOrWhiteSpace(idOrUsername)) await viewModel.LoadOwnAsync().ConfigureAwait(true);
      else await LoadPublicProfileAsync().ConfigureAwait(true);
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
    if (changed || lastAdministrator != IsAdministrator)
    {
      viewModel.ClearAdminLandingPages();
      lastAdministrator = IsAdministrator;
    }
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
