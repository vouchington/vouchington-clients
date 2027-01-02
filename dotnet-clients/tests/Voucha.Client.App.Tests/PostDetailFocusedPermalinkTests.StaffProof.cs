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
    if (matches)
    {
      Assert.Contains(panel.Children.OfType<Label>(), label => label.Text == post.ReviewTopicRatings![0].Topic.Name + " · Rating: 5");
      Assert.Contains(panel.Children.OfType<Label>(), label => label.Text == post.ReviewTopicRatings![1].Topic.Name + " · Rating: 3");
    }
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

  [Fact]
  public async Task StaffProofPreviewWithdrawsVerificationWhenAPageCannotRender()
  {
    PrepareCollapseResources();
    using var copy = UiCopy.PushLocalization(UiLocalization.English);
    using var handler = new StaffProofHandler();
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var session = new SessionStore(new(new User("admin", "admin", Roles: ["administrator"])));
    var model = StaffProofViewModel.ForPost(StaffProofHandler.Post, session, new VouchaApiClient(http))!;
    Action? reject = null;
    var image = new Image();
    var panel = new StaffProofPanel(model, null, () => Task.CompletedTask, (bytes, failed) =>
    {
      if (bytes.SequenceEqual(handler.File)) reject = failed;
      return image;
    });
    await panel.LoadAsync();
    Assert.DoesNotContain(panel.Children.OfType<Button>(), b => b.AutomationId == UiMessageKey.SharedProofDownload.Value);
    var button = Assert.Single(panel.Children.OfType<Button>(), b => b.AutomationId == UiMessageKey.NativeDotnetCsharpEditorPreview.Value);
    // A post rerender during the status recheck must not drop the newly prepared preview.
    handler.BeforeStatusRead = panel.Render;
    button.SendClicked();
    await PageTestWait.WaitUntilAsync(() => !model.Busy);
    Assert.Contains(image, panel.Children);
    Assert.True(model.CanVerify);
    Assert.NotNull(reject);
    reject();
    Assert.DoesNotContain(image, panel.Children);
    Assert.False(model.CanVerify);
    Assert.Equal(UiMessageKey.SharedProofLoadFailed, model.Message);
  }
}
