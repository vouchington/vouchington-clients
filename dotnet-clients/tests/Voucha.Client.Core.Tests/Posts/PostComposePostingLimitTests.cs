using System.Net;
using System.Net.Http.Headers;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Posts;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.Core.Tests.Posts;

public sealed class PostComposePostingLimitTests
{
  [Theory]
  [InlineData("native.posts.create.cooldown", false)]
  [InlineData("native.posts.create.quota", true)]
  public async Task BodyDelayWinsAndTheDraftCanBeRetried(string fixture, bool upgrade)
  {
    using var handler = new LimitHandler(ApiFixtureLoader.LoadResponse(fixture), 12);
    using var composer = Create(handler);
    Assert.False(await composer.PublishAsync(TestContext.Current.CancellationToken));
    Assert.Equal(Expected(420), composer.ErrorMessage);
    Assert.Equal(upgrade, composer.CanViewPlans);
    Assert.Equal("Travel plans", composer.Title);
    Assert.Equal("Where should we go? #travel", composer.Markdown);
    Assert.False(await composer.PublishAsync(TestContext.Current.CancellationToken));
    Assert.Equal("Vouchington API request failed with HTTP 429.", composer.ErrorMessage);
    Assert.False(composer.CanViewPlans);
    Assert.Equal(2, handler.Keys.Count);
    Assert.Equal(handler.Keys.First(), handler.Keys.Last());
  }

  [Theory]
  [InlineData("""{"error":{"code":"POSTING_COOLDOWN","can_upgrade":true}}""", 30, 30)]
  [InlineData("""{"code":"CONTRIBUTION_QUOTA_EXCEEDED","retry_after_seconds":-4,"can_upgrade":"true"}""", 74, 74)]
  [InlineData("""{"code":"CONTRIBUTION_QUOTA_EXCEEDED","retry_after_seconds":"broken","can_upgrade":false}""", 0, 0)]
  [InlineData("""{"code":"POSTING_COOLDOWN","retry_after_seconds":2147483648}""", 19, 19)]
  [InlineData("""{"code":"POSTING_COOLDOWN","retry_after_seconds":"broken"}""", 19, 19)]
  [InlineData("""{"code":"POSTING_COOLDOWN","retry_after_seconds":0}""", null, 0)]
  public async Task UnusableBodyDelaysUseTheHeaderOrRetryLater(string body, int? header, int wait)
  {
    using var handler = new LimitHandler(body, header);
    using var composer = Create(handler);
    Assert.False(await composer.PublishAsync(TestContext.Current.CancellationToken));
    Assert.Equal(wait == 0 ? "You have reached the posting limit. Please try again later." : Expected(wait),
        composer.ErrorMessage);
    Assert.False(composer.CanViewPlans);
  }

  [Fact]
  public void HeaderDeadlinesUseTheReceiptTimeAndRejectOutOfRangeWaits()
  {
    var now = FixedClock.Now;
    var date = new VouchaApiException(HttpStatusCode.TooManyRequests, null) { RetryAfterDate = now.AddSeconds(12) };
    Assert.Equal(now.AddSeconds(12), date.PostingRetryDeadline(now));
    Assert.Null(date.PostingRetryDeadline(now.AddSeconds(15)));
    var invalid = new VouchaApiException(HttpStatusCode.TooManyRequests, null, TimeSpan.MaxValue);
    Assert.Null(invalid.PostingRetryDeadline(now));
    var fractional = new VouchaApiException(HttpStatusCode.TooManyRequests, null, TimeSpan.FromSeconds(4.1));
    Assert.Equal(now.AddSeconds(5), fractional.PostingRetryDeadline(now));
    Assert.Null(fractional.PostingRetryDeadline(DateTimeOffset.MaxValue));
  }

  [Fact]
  public async Task LocaleRefreshKeepsTheOriginalDeadline()
  {
    using var handler = new LimitHandler(ApiFixtureLoader.LoadResponse("native.posts.create.quota"), null);
    using var locale = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    var clock = new FixedClock();
    using var composer = Create(handler, locale, clock);
    Assert.False(await composer.PublishAsync(TestContext.Current.CancellationToken));
    Assert.Equal(Expected(420), composer.ErrorMessage);
    var notified = false;
    composer.PropertyChanged += (_, args) => notified |= args.PropertyName == nameof(composer.ErrorMessage);

    clock.Elapsed = TimeSpan.FromMinutes(2);
    locale.ApplySavedLocale("es");
    Assert.True(notified);
    var time = FixedClock.Now.AddSeconds(420).ToString("G", locale.Culture);
    Assert.Equal($"Has alcanzado el límite de publicaciones. Puedes volver a intentarlo {time}.", composer.ErrorMessage);
    Assert.True(composer.CanViewPlans);
  }

  private static string Expected(int seconds) => "You have reached the posting limit. You can try again " +
      FixedClock.Now.AddSeconds(seconds).ToString("G", UiLocalization.English.Culture) + ".";

  private static PostComposeViewModel Create(
      HttpMessageHandler handler, UiLocaleController? locale = null, FixedClock? clock = null) =>
      new(new ApiPostsService(new VouchaApiClient(new HttpClient(handler) { BaseAddress = new Uri("https://api.test") })),
          new AppConfig(new Uri("https://api.test"), "site-key", true),
          localization: locale is null ? null : new UiLocalization(locale), localeController: locale,
          clock: clock ?? new FixedClock())
      {
        Title = "Travel plans",
        Markdown = "Where should we go? #travel",
      };

  private sealed class FixedClock : TimeProvider
  {
    internal static readonly DateTimeOffset Now = new(2026, 12, 31, 23, 59, 45, TimeSpan.Zero);
    public TimeSpan Elapsed { get; set; }
    public override DateTimeOffset GetUtcNow() => Now + Elapsed;
    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
  }

  private sealed class LimitHandler(string body, int? header) : HttpMessageHandler
  {
    public List<string> Keys { get; } = [];

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      Keys.Add(request.Headers.GetValues("Idempotency-Key").Single());
      var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests)
      {
        Content = new StringContent(Keys.Count == 1 ? body : """{"code":"OTHER","message":"Other error"}"""),
      };
      if (header.HasValue) response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(header.Value));
      return Task.FromResult(response);
    }
  }
}
