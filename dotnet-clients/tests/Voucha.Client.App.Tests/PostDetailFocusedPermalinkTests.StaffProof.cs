using System.Text.Json;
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
  [Fact]
  public async Task StaffProofShowsTheCompleteExperienceClaimsInTheReviewPanel()
  {
    PrepareCollapseResources();
    using var copy = UiCopy.PushLocalization(UiLocalization.English);
    using var handler = new StaffProofHandler();
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var session = new SessionStore(new(new User("admin", "admin", Roles: ["administrator"])));
    var data = JsonSerializer.SerializeToNode(StaffProofHandler.Post with { PostType = "experience" }, VouchaApiJson.Options)!;
    data["structured_data"] = JsonSerializer.SerializeToNode(new
    {
      credit_limit = new { amount = 500, currency = "usd" },
      bonus_requirements = "Pay <twice>",
    });
    var post = data.Deserialize<Post>(VouchaApiJson.Options)!;
    var model = StaffProofViewModel.ForPost(post, session, new VouchaApiClient(http))!;
    var panel = new StaffProofPanel(model, null, () => Task.CompletedTask);
    await panel.LoadAsync();
    var labels = panel.Children.OfType<Label>();
    Assert.Contains(labels, label => label.Text?.EndsWith("5 USD", StringComparison.Ordinal) == true);
    Assert.Contains(labels, label => label.Text?.EndsWith("Pay <twice>", StringComparison.Ordinal) == true);
    panel.Close();
    Assert.Empty(panel.Children);
  }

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
