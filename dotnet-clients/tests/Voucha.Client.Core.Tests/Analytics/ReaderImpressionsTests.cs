using System.Text.Json;
using Voucha.Client.Core.Analytics;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Tests.LandingPages;
using Xunit;

namespace Voucha.Client.Core.Tests.Analytics;

public sealed class ReaderImpressionsTests
{
  private const string Scope = "00000000-0000-7000-8000-000000000001";
  private const string First = "00000000-0000-7000-8000-000000000002";
  private const string Second = "00000000-0000-7000-8000-000000000003";

  [Theory]
  [InlineData("news", null, "rss_feed_item")]
  [InlineData("feed_news", null, "rss_feed_item")]
  [InlineData("community_news", Scope, "rss_feed_item")]
  [InlineData("topic_news", Scope, "rss_feed_item")]
  [InlineData("posts", null, "post")]
  [InlineData("feed_posts", null, "post")]
  [InlineData("profile_posts", Scope, "post")]
  [InlineData("community_posts", Scope, "post")]
  [InlineData("topic_posts", Scope, "post")]
  [InlineData("topics", null, "topic")]
  [InlineData("communities", null, "community")]
  [InlineData("sources", null, "rss_feed")]
  public async Task OnlyFirstIntersectionInEachListReachesTheWire(string kind, string? id, string item)
  {
    using var handler = new SessionProductSurfaceAnalyticsTests.RecordingHandler();
    using var http = new HttpClient(handler) { BaseAddress = new("https://api.test") };
    var flush = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var signals = new SessionProductSurfaceAnalytics(new VouchaApiClient(http), new PublicLandingSession(),
        token => flush.Task.WaitAsync(token));
    var list = Assert.IsType<ReaderImpressions>(signals.BeginList(new(kind, id)));
    Assert.Empty(handler.Paths);
    list.Intersect("not-an-id", 3);
    list.Intersect(First, -1);
    list.Intersect(First, 3);
    list.Intersect(First, 0);
    list.Intersect(Second, 6);
    signals.BeginList(new(kind, id))!.Intersect(First, 0);
    flush.SetResult();
    await signals.LastDispatch.WaitAsync(TestContext.Current.CancellationToken);
    Assert.Equal("/api/v1/events", Assert.Single(handler.Paths));
    using var body = JsonDocument.Parse(Assert.Single(handler.Bodies)!);
    var events = body.RootElement.GetProperty("events").EnumerateArray().ToArray();
    Assert.Equal([First, Second, First], events.Select(e => e.GetProperty("item_id").GetString()));
    Assert.Equal([3, 6, 0], events.Select(e => e.GetProperty("position").GetInt32()));
    Assert.All(events, e =>
    {
      Assert.Equal("impression", e.GetProperty("type").GetString());
      Assert.Equal(item, e.GetProperty("item_kind").GetString());
      Assert.Equal(kind, e.GetProperty("list_kind").GetString());
      Assert.Equal(id is not null, e.TryGetProperty("list_id", out var scope));
      if (id is not null) Assert.Equal(id, scope.GetString());
      Assert.Equal(id is null ? 5 : 6, e.EnumerateObject().Count());
    });
  }

  [Fact]
  public void RejectsInvalidScopesAndDoesNotTransferObservationsBetweenViewers()
  {
    using var handler = new SessionProductSurfaceAnalyticsTests.RecordingHandler();
    using var http = new HttpClient(handler) { BaseAddress = new("https://api.test") };
    var session = new PublicLandingSession();
    var signals = new SessionProductSurfaceAnalytics(new VouchaApiClient(http), session, _ => Task.CompletedTask);
    Assert.Null(signals.BeginList(new("feed_posts", Scope)));
    Assert.Null(signals.BeginList(new("community_posts")));
    Assert.Null(signals.BeginList(new("profile_posts", "slug")));
    Assert.Null(signals.BeginList(new("unknown")));
    var list = Assert.IsType<ReaderImpressions>(signals.BeginList(new("news")));
    http.DefaultRequestHeaders.Add("Sec-GPC", "1");
    Assert.Null(signals.BeginList(new("news")));
    list.Intersect(First, 1);
    http.DefaultRequestHeaders.Remove("Sec-GPC");
    session.Set("next");
    list.Intersect(Second, 2);
    session.Set(null);
    Assert.Null(signals.BeginList(new("news")));
    Assert.Empty(handler.Paths);
  }
}
