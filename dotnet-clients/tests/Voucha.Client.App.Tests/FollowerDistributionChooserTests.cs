using System.Net;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.FollowerDistributions;
using Xunit;

namespace Voucha.Client.App.Tests;

public sealed partial class FollowerDistributionRecipientAvatarTests
{
  private const string DirectSend = "Send to followers";
  private const string QuickShare = "Share with followers";

  [Theory]
  [InlineData(DirectSend)]
  [InlineData("Cancel")]
  public async Task SendAndCancelDoNotWaitForTheOpeningLookup(string action)
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    using var handler = new PendingAudience();
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var session = new LimitSession();
    using var state = new FollowerDistributionViewModel(new FriendsService([]), new VouchaApiClient(http),
        FollowerDistributionTargetKind.Post, "target", session);
    var page = new FollowerDistributionChooserPage(state, "target", session);
    var navigation = new ContentPage().Navigation;
    var choice = page.ShowAsync(navigation, true);
    Assert.True(state.IsCheckingAudience);
    Assert.False(ChooserButton(page, QuickShare).IsEnabled);
    Assert.False(ChooserButton(page, "Share with a note").IsEnabled);
    Assert.Equal("Loading", Assert.Single(Descendants<Label>(page)).Text);
    ((IButtonController)ChooserButton(page, action)).SendClicked();
    await AwaitComposerTransitionAsync(choice, "chooser returns while audience is pending", TestContext.Current.CancellationToken);
    Assert.Equal(action == DirectSend ? action : null, await choice);
    Assert.True(handler.Token.IsCancellationRequested);
    Assert.False(state.IsCheckingAudience);
    Assert.True(state.CanSubmit);
    Assert.Null(state.ProfileAudience);
    Assert.Empty(navigation.ModalStack);
  }

  [Theory]
  [InlineData(HttpStatusCode.OK, "On your profile: Followers")]
  [InlineData(HttpStatusCode.ServiceUnavailable, "Service temporarily unavailable. Please try again later.")]
  [InlineData(HttpStatusCode.TooManyRequests, "Too many requests. Please try again later.")]
  public async Task ChooserRefreshesAudienceOrFailureBeforeAnyChoice(HttpStatusCode status, string title)
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    using var handler = new PendingAudience(status);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var session = new LimitSession();
    using var state = new FollowerDistributionViewModel(new FriendsService([]), new VouchaApiClient(http),
        FollowerDistributionTargetKind.Post, "target", session);
    var page = new FollowerDistributionChooserPage(state, "target", session);
    var read = page.LoadAudienceAsync();
    Assert.True(ChooserButton(page, DirectSend).IsEnabled);
    Assert.False(ChooserButton(page, QuickShare).IsEnabled);
    handler.Release.SetResult();
    await AwaitComposerTransitionAsync(read, "audience result displayed", TestContext.Current.CancellationToken);
    Assert.Equal(title, Assert.Single(Descendants<Label>(page)).Text);
    Assert.Equal(status == HttpStatusCode.OK, ChooserButton(page, QuickShare).IsEnabled);
    Assert.Equal(status == HttpStatusCode.OK, ChooserButton(page, "Share with a note").IsEnabled);
    Assert.Equal(status != HttpStatusCode.OK, ChooserButton(page, "Try Again").IsVisible);
    var action = status == HttpStatusCode.OK ? QuickShare : DirectSend;
    ((IButtonController)ChooserButton(page, action)).SendClicked();
    await AwaitComposerTransitionAsync(page.Choice, "selected action returned", TestContext.Current.CancellationToken);
    Assert.Equal(action, await page.Choice);
  }

  [Fact]
  public async Task AccountChangeDuringPendingLookupDismissesWithoutChoosingOrPosting()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    using var handler = new PendingAudience();
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var session = new LimitSession();
    using var state = new FollowerDistributionViewModel(new FriendsService([]), new VouchaApiClient(http),
        FollowerDistributionTargetKind.Post, "target", session);
    var page = new FollowerDistributionChooserPage(state, "target", session);
    var navigation = new ContentPage().Navigation;
    var choice = page.ShowAsync(navigation, true);
    Assert.True(state.IsCheckingAudience);
    session.SwitchAccount();
    handler.Release.SetResult();
    await AwaitComposerTransitionAsync(choice, "stale audience dismissed", TestContext.Current.CancellationToken);
    Assert.Null(await choice);
    Assert.Equal(1, handler.Reads);
    Assert.Null(state.ProfileAudience);
    Assert.Empty(navigation.ModalStack);
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task SessionEventDismissesChooserBeforeOrAfterAudienceArrives(bool pending)
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    using var handler = new PendingAudience();
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var session = new LimitSession();
    using var state = new FollowerDistributionViewModel(new FriendsService([]), new VouchaApiClient(http),
        FollowerDistributionTargetKind.Post, "target", session);
    var page = new FollowerDistributionChooserPage(state, "target", session);
    var navigation = new ContentPage().Navigation;
    var choice = page.ShowAsync(navigation, true);
    var token = TestContext.Current.CancellationToken;
    if (!pending)
    {
      var enabled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
      var share = ChooserButton(page, QuickShare);
      share.PropertyChanged += (_, args) =>
      {
        if (args.PropertyName == nameof(Button.IsEnabled) && share.IsEnabled) enabled.TrySetResult();
      };
      handler.Release.SetResult();
      await AwaitComposerTransitionAsync(enabled.Task, "share enabled after audience lookup", token);
    }

    Assert.Equal(pending, state.IsCheckingAudience);
    Assert.Same(page, Assert.Single(navigation.ModalStack));
    session.SwitchAccount(notify: true);
    Assert.True(page.Choice.IsCompletedSuccessfully);
    await AwaitComposerTransitionAsync(choice, "session event dismissed chooser", token);
    Assert.Null(await choice);
    Assert.Empty(navigation.ModalStack);
    if (pending)
    {
      Assert.True(handler.Token.IsCancellationRequested);
      handler.Release.SetResult();
    }
    Assert.Equal(1, handler.Reads);
  }

  [Fact]
  public async Task RetryUpdatesTheSameChooserWithoutChoosingAProfileAction()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    using var handler = new PendingAudience(HttpStatusCode.ServiceUnavailable);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var session = new LimitSession();
    using var state = new FollowerDistributionViewModel(new FriendsService([]), new VouchaApiClient(http),
        FollowerDistributionTargetKind.Post, "target", session);
    var page = new FollowerDistributionChooserPage(state, "target", session);
    handler.Release.SetResult();
    await page.LoadAudienceAsync();
    var retry = ChooserButton(page, "Try Again");
    Assert.True(retry.IsVisible);
    var share = ChooserButton(page, QuickShare);
    Assert.False(share.IsEnabled);
    var enabled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    share.PropertyChanged += (_, args) =>
    {
      if (args.PropertyName == nameof(Button.IsEnabled) && share.IsEnabled) enabled.TrySetResult();
    };
    ((IButtonController)retry).SendClicked();
    await AwaitComposerTransitionAsync(enabled.Task, "share enabled after retry", TestContext.Current.CancellationToken);
    Assert.Equal(2, handler.Reads);
    Assert.False(retry.IsVisible);
    Assert.Equal("On your profile: Followers", Assert.Single(Descendants<Label>(page)).Text);
    Assert.False(page.Choice.IsCompleted);
  }

  private static Button ChooserButton(Page page, string text) =>
      Assert.Single(Descendants<Button>(page), button => button.Text == text);

  private sealed class PendingAudience(HttpStatusCode status = HttpStatusCode.OK) : HttpMessageHandler
  {
    public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public CancellationToken Token { get; private set; }
    public int Reads { get; private set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      Assert.Equal(HttpMethod.Get, request.Method);
      Assert.Equal("/api/v1/my/identity", request.RequestUri!.AbsolutePath);
      Reads++;
      Token = cancellationToken;
      await AwaitComposerTransitionAsync(Release.Task, "held audience response released", cancellationToken);
      return new HttpResponseMessage(Reads == 1 ? status : HttpStatusCode.OK)
      {
        Content = new StringContent("""{"identity":{"id":"viewer","username":"name","shares_visibility":"followers"}}"""),
      };
    }
  }
}
