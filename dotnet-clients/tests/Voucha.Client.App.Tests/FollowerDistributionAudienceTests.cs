using System.Net;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App.Pages;
using Voucha.Client.Core;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.FollowerDistributions;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.App.Tests;

public sealed partial class FollowerDistributionRecipientAvatarTests
{
  [Fact]
  public async Task ChangedAudienceAndFailedRecheckBothNeedAnotherExplicitChoice()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    const string followers = """{"identity":{"id":"viewer","username":"name","shares_visibility":"followers"}}""";
    const string everyone = """{"identity":{"id":"viewer","username":"name","shares_visibility":"everyone"}}""";
    using var handler = new RecordingHandler([
        new("""{"follower_distribution_note_max":10,"follower_distribution_recipients_max":2}"""),
        new(followers), new(everyone), new("{}", HttpStatusCode.ServiceUnavailable), new(followers),
    ]);
    var session = new Member();
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var model = new FollowerDistributionViewModel(new FriendsService([]), new VouchaApiClient(http),
        FollowerDistributionTargetKind.Post, "target", session);
    var token = TestContext.Current.CancellationToken;
    await model.LoadRecipientLimitAsync(token);
    await model.CheckAudienceAsync(token);
    var page = new FollowerDistributionSendPage(model, "viewer", session, new AppConfig(http.BaseAddress), share: true);
    var share = Assert.Single(Descendants<Button>(page), b => b.Text == "Share with followers");
    var cancel = Assert.Single(Descendants<Button>(page), b => b.AutomationId == "follower-distribution-cancel");
    var retry = Assert.Single(Descendants<Button>(page), b => b.AutomationId == "follower-audience-retry");
    var profile = Assert.Single(Descendants<Label>(page), b => b.AutomationId == "follower-profile-audience");
    var note = Assert.Single(Descendants<Editor>(page));
    Assert.Equal("On your profile: Followers", profile.Text);
    note.Text = "draft";

    await ConfirmAsync();
    Assert.Equal("On your profile: Everyone", profile.Text);
    Assert.True(share.IsEnabled);
    await ConfirmAsync();
    Assert.False(share.IsEnabled);
    Assert.True(retry.IsVisible);
    var refreshed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    share.PropertyChanged += (_, args) =>
    {
      if (args.PropertyName == nameof(Button.IsEnabled) && share.IsEnabled) refreshed.TrySetResult();
    };
    ((IButtonController)retry).SendClicked();
    await AwaitComposerTransitionAsync(refreshed.Task, "Share enabled after audience retry", token);
    Assert.Equal("On your profile: Followers", profile.Text);
    Assert.Equal("draft", note.Text);
    Assert.True(share.IsEnabled);
    Assert.All(handler.Requests, request => Assert.Equal(HttpMethod.Get, request.Method));
    Assert.Equal(5, handler.Requests.Count);

    async Task ConfirmAsync()
    {
      var restored = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
      cancel.PropertyChanged += (_, args) =>
      {
        if (args.PropertyName == nameof(Button.IsEnabled) && cancel.IsEnabled) restored.TrySetResult();
      };
      ((IButtonController)share).SendClicked();
      await AwaitComposerTransitionAsync(restored.Task, "Cancel restored after audience confirmation", token);
      Assert.Equal("draft", note.Text);
    }
  }
}
