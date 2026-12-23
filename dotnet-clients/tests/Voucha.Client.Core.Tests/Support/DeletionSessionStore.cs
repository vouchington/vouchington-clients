using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Tests.Support;

namespace Voucha.Client.Core.Tests.Support
{
  /// <summary>A signed-in member whose account and native session a test can replace.</summary>
  internal sealed class DeletionSessionStore : ISessionStore
  {
    public event EventHandler<SessionChangedEventArgs>? SessionChanged;
    public SessionSnapshot Current { get; private set; } = SessionSnapshot.Anonymous;

    public void Change(string? accountId, long epoch)
    {
      Current = new SessionSnapshot(accountId is null ? null : new User(accountId, "member")) { NativeSessionEpoch = epoch };
      SessionChanged?.Invoke(this, new SessionChangedEventArgs(Current));
    }

    public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task SignOutAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
  }
}

namespace Voucha.Client.Core.Tests.Settings
{
  public sealed partial class SettingsViewModelTests
  {
    internal static DeletionSessionStore SignedIn(string accountId)
    {
      var store = new DeletionSessionStore();
      store.Change(accountId, 1);
      return store;
    }
  }
}
