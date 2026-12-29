using Voucha.Client.Core.Auth;

namespace Voucha.Client.App.Pages;

public partial class ProfilePage
{
  private ISessionStore sessionStore = new AnonymousSessionStore();
  private readonly SessionChangedSubscription sessionChangedSubscription = new();
  private bool lastStaffViewer;
  private bool hasLoaded = true;
  private readonly Voucha.Client.Core.Profiles.NativeUserProfileScope initialScope = Voucha.Client.Core.Profiles.NativeUserProfileScope.Overview;
  private string? idOrUsername;
  internal Task SessionRefreshTask { get; private set; } = Task.CompletedTask;

  internal void AttachMetricSession(ISessionStore store, string? profile = null)
  {
    idOrUsername = profile;
    sessionStore = store;
    RefreshViewerState();
    sessionChangedSubscription.TryAttach(store, (_, _) => SessionRefreshTask = RefreshAfterSessionChangedAsync());
  }
}
