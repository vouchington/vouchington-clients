using Microsoft.Maui.Controls;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Posts;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.App.Tests;

public sealed partial class PostDetailFocusedPermalinkTests
{
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task StaffProofRequiresMatchingDisplayedRatingsAndSavedDownload(bool matches)
  {
    PrepareCollapseResources();
    using var copy = UiCopy.PushLocalization(UiLocalization.English);
    using var handler = new StaffProofHandler();
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var session = new SessionStore(new(new User("admin", "admin", Roles: ["administrator"])));
    var post = matches ? StaffProofHandler.Post : StaffProofHandler.Post with { ReviewTopicRatings = [] };
    var model = StaffProofViewModel.ForPost(post, session, new VouchaApiClient(http))!;
    var refreshed = false;
    var panel = new StaffProofPanel(model, (bytes, active) => Task.FromResult(active() && bytes.SequenceEqual(handler.File)),
        () => { refreshed = true; return Task.CompletedTask; });
    var page = new PostDetailPage();
    page.FindByName<ContentView>("StaffProofHost").Content = panel;
    await panel.LoadAsync();
    Button Action(UiMessageKey key) => Assert.Single(panel.Children.OfType<Button>(), b => b.AutomationId == key.Value);
    Assert.False(Action(UiMessageKey.SharedProofVerify).IsEnabled);
    Action(UiMessageKey.SharedProofDownload).SendClicked();
    await PageTestWait.WaitUntilAsync(() => !model.Busy);
    Assert.Equal(matches, Action(UiMessageKey.SharedProofVerify).IsEnabled);
    Action(matches ? UiMessageKey.SharedProofVerify : UiMessageKey.SharedProofRefreshPostDetails).SendClicked();
    await PageTestWait.WaitUntilAsync(() => refreshed && !model.Busy);
    Assert.Equal(matches, handler.Verification is not null);
    panel.Close();
    Assert.Empty(panel.Children);
  }
}
