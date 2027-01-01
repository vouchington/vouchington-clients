using System.Net;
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
  [InlineData(null)]
  public async Task SendAndCancelDoNotWaitForTheOpeningLookup(string? action)
  {
    using var handler = new PendingAudience();
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var state = new FollowerDistributionViewModel(new FriendsService([]), new VouchaApiClient(http),
        FollowerDistributionTargetKind.Post, "target", new Member());

    var choice = FollowerDistributionActions.ChooseAsync(state, "target", true, (_, options) =>
    {
      Assert.Contains(DirectSend, options);
      Assert.Contains(QuickShare, options);
      Assert.True(state.IsCheckingAudience);
      return Task.FromResult(action);
    });
    try
    {
      await AwaitComposerTransitionAsync(choice, "chooser returns while audience is pending", TestContext.Current.CancellationToken);
      Assert.Equal(action, await choice);
      Assert.True(handler.Token.IsCancellationRequested);
      Assert.False(state.IsCheckingAudience);
      Assert.True(state.CanSubmit);
      Assert.Null(state.ProfileAudience);
    }
    finally { handler.Release.TrySetResult(); }
  }

  [Theory]
  [InlineData(HttpStatusCode.OK, "On your profile: Followers")]
  [InlineData(HttpStatusCode.ServiceUnavailable, "Service temporarily unavailable. Please try again later.")]
  [InlineData(HttpStatusCode.TooManyRequests, "Too many requests. Please try again later.")]
  public async Task PendingQuickShareNeverPostsBeforeTheConfirmedAudienceIsShown(HttpStatusCode status, string title)
  {
    using var handler = new PendingAudience(status);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var state = new FollowerDistributionViewModel(new FriendsService([]), new VouchaApiClient(http),
        FollowerDistributionTargetKind.Post, "target", new Member());
    var displayed = 0;
    var chooser = FollowerDistributionActions.ChooseAsync(state, "target", true, (message, options) =>
    {
      Assert.Contains(DirectSend, options);
      if (++displayed == 1)
      {
        Assert.True(state.IsCheckingAudience);
        handler.Release.SetResult();
        return Task.FromResult<string?>(QuickShare);
      }
      Assert.Equal(title, message);
      Assert.Equal(status == HttpStatusCode.OK, options.Contains(QuickShare));
      return Task.FromResult<string?>(status == HttpStatusCode.OK ? QuickShare : DirectSend);
    });
    await AwaitComposerTransitionAsync(chooser, "audience confirmation after lookup", TestContext.Current.CancellationToken);
    var choice = await chooser;
    Assert.Equal(status == HttpStatusCode.OK ? QuickShare : DirectSend, choice);
    Assert.Equal(2, displayed);
  }

  private sealed class PendingAudience(HttpStatusCode status = HttpStatusCode.OK) : HttpMessageHandler
  {
    public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public CancellationToken Token { get; private set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      Assert.Equal(HttpMethod.Get, request.Method);
      Assert.Equal("/api/v1/my/identity", request.RequestUri!.AbsolutePath);
      Token = cancellationToken;
      await AwaitComposerTransitionAsync(Release.Task, "held audience response released", cancellationToken);
      return new HttpResponseMessage(status)
      {
        Content = new StringContent("""{"identity":{"id":"viewer","username":"name","shares_visibility":"followers"}}"""),
      };
    }
  }
}
