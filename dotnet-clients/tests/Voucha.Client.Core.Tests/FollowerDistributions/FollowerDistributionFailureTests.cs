using System.Net;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.FollowerDistributions;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.Core.Tests.FollowerDistributions;

public sealed partial class FollowerDistributionViewModelTests
{
  [Theory]
  [InlineData(0)]
  [InlineData(-10)]
  [InlineData(120)]
  public async Task QuickShareOnlyShowsFutureRetryDatesForTheOriginalViewer(int seconds)
  {
    var clock = new RateLimitClock();
    var deadline = clock.GetUtcNow().AddSeconds(seconds);
    using var handler = new Throttle(deadline);
    var session = new DistributionSession();
    using var model = new FollowerDistributionViewModel(new Friends(), Client(new OwnerIdentity(handler)),
        FollowerDistributionTargetKind.Post, "post", session, clock);
    await model.CheckAudienceAsync(TestContext.Current.CancellationToken);
    Assert.False(await model.ShareAsync(TestContext.Current.CancellationToken));
    var locale = UiLocalization.English;
    var expected = locale.Localize(UiMessageKey.SharedRateLimitRetryLater);
    if (seconds > 0) expected += " " + deadline.ToString("G", locale.Culture);
    Assert.Equal(expected, model.FailureMessage(true, locale));
    session.Current = new(new User("another", "another"));
    Assert.Empty(model.FailureMessage(true, locale));
  }

  [Theory]
  [InlineData(true, true)]
  [InlineData(true, false)]
  [InlineData(false, true)]
  [InlineData(false, false)]
  public async Task OnlyARequestTimeoutShowsConnectionGuidanceAfterCancellation(bool share, bool timedOut)
  {
    using var handler = new CancelledDistribution(timedOut);
    using var model = new FollowerDistributionViewModel(new Friends(), Client(new OwnerIdentity(handler)),
        FollowerDistributionTargetKind.Post, "post", new DistributionSession());
    var token = TestContext.Current.CancellationToken;
    await model.LoadRecipientLimitAsync(token);
    model.Note = "draft";
    if (share) await model.CheckAudienceAsync(token);

    Assert.False(share ? await model.ShareAsync(token) : await model.SubmitAsync(token));
    Assert.IsAssignableFrom<OperationCanceledException>(model.Error);
    var key = timedOut ? UiMessageKey.ExtractedAuthLoginFormUnableToConnectPleaseTryAgainA2f03233
        : share ? UiMessageKey.NativeSwiftFollowerDistributionUnableToShare : UiMessageKey.NativeSwiftFollowerDistributionUnableToSend;
    Assert.Equal(UiLocalization.English.Localize(key), model.FailureMessage(share, UiLocalization.English));
    Assert.Equal("draft", model.Note);
  }

  [Theory]
  [InlineData(HttpStatusCode.BadGateway)]
  [InlineData(HttpStatusCode.ServiceUnavailable)]
  [InlineData(HttpStatusCode.GatewayTimeout)]
  public async Task ServiceOutageGuidanceTakesPrecedenceOverTheShareOrSendFallback(HttpStatusCode status)
  {
    using var handler = new Api.RecordingHandler([new("{}", status), new("{}", status)]);
    using var model = new FollowerDistributionViewModel(new Friends(), Client(new OwnerIdentity(handler)),
        FollowerDistributionTargetKind.Post, "post", new DistributionSession());
    var locale = UiLocalization.English;
    var expected = locale.Localize(UiMessageKey.ExtractedCommunitiesPersonalEvalsUnavailable);
    await model.CheckAudienceAsync(Token);
    Assert.False(await model.ShareAsync(Token));
    Assert.Equal(expected, model.FailureMessage(true, locale));
    Assert.False(await model.SubmitAsync(Token));
    Assert.Equal(expected, model.FailureMessage(false, locale));
    Assert.Equal(["/api/v1/posts/post/shares", "/api/v1/posts/post/sends"], handler.Requests.Select(request => request.PathAndQuery));
  }

  private sealed class CancelledDistribution(bool timedOut) : HttpMessageHandler
  {
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      if (request.RequestUri!.AbsolutePath == "/api/v1/content-limits")
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
          Content = new StringContent("""{"follower_distribution_note_max":8,"follower_distribution_recipients_max":2}"""),
        });
      Assert.Equal(HttpMethod.Post, request.Method);
      throw new TaskCanceledException("diagnostic", timedOut ? new TimeoutException() : null, cancellationToken);
    }
  }

  [Theory]
  [InlineData("native.posts.followers.share-moderated", true)]
  [InlineData("native.rss-feed-items.followers.send-moderated", false)]
  public async Task ModeratedResponsesKeepTheDraftAndExplainHowToRetry(string id, bool share)
  {
    using var handler = new Api.RecordingHandler([
        new("""{"follower_distribution_note_max":20,"follower_distribution_recipients_max":2}""", HttpStatusCode.OK),
        new(ApiFixtureLoader.LoadResponse(id), HttpStatusCode.BadRequest),
    ]);
    var kind = share ? FollowerDistributionTargetKind.Post : FollowerDistributionTargetKind.RssFeedItem;
    using var model = new FollowerDistributionViewModel(new Friends(), Client(new OwnerIdentity(handler)),
        kind, "target", new DistributionSession());
    await model.LoadRecipientLimitAsync(Token);
    if (share) await model.CheckAudienceAsync(Token);
    model.Note = "Example note";
    Assert.False(share ? await model.ShareAsync(Token) : await model.SubmitAsync(Token));
    Assert.Equal("MODERATION_VIOLATION", Assert.IsType<VouchaApiException>(model.Error).ErrorCode);
    Assert.Equal("This note violates the content policy. Edit it and try again.",
        model.FailureMessage(share, UiLocalization.English));
    Assert.Equal("Example note", model.Note);
  }

  private sealed class RateLimitClock : TimeProvider
  {
    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    public override DateTimeOffset GetUtcNow() => new(2027, 1, 1, 14, 0, 0, TimeSpan.Zero);
  }

  private sealed class Throttle(DateTimeOffset retryAt) : HttpMessageHandler
  {
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
      response.Headers.RetryAfter = new(retryAt);
      return Task.FromResult(response);
    }
  }
}
