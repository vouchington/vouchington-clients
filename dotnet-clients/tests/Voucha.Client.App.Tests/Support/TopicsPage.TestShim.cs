using Voucha.Client.Core.Auth;
using Voucha.Client.Core.FollowerDistributions;

namespace Voucha.Client.App.Pages
{
  public partial class TopicsPage
  {
    private void OnImportExportClicked(object? sender, EventArgs e) { }
  }

  public partial class NewsFeedsPage
  {
    private void OnImportExportClicked(object? sender, EventArgs e) { }
  }

  internal static class FollowerDistributionActions
  {
    public static bool CanSendPost(ISessionStore sessionStore, string? createdById, string postType, string? parentId, string? privacy, string? broadcast) => false;
    public static bool CanSendRssItem(ISessionStore sessionStore) => false;
    public static Task ShowAsync(Microsoft.Maui.Controls.Page page, IServiceProvider services,
        ISessionStore sessionStore, FollowerDistributionTargetKind kind, string id) => Task.CompletedTask;
  }
}
