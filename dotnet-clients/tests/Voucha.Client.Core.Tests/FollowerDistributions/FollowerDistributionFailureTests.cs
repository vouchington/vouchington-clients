using System.Net;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.FollowerDistributions;
using Voucha.Client.Core.Localization;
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
