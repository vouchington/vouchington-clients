using System.Net;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.NewsFeeds;
using Xunit;

namespace Voucha.Client.Core.Tests.NewsFeeds;

public sealed class NewsFeedLinkTests
{
  [Theory]
  [InlineData(NewsFeedKind.News, "/feed/news", "/api/v1/feeds/rss_feed_items/any?limit=20&media_type=article")]
  [InlineData(NewsFeedKind.News, "/feed/news/friends", "/api/v1/feeds/rss_feed_items/follow_users?limit=20&media_type=article")]
  [InlineData(NewsFeedKind.News, "/feed/news/communities", "/api/v1/feeds/rss_feed_items/follow_communities?limit=20&media_type=article")]
  [InlineData(NewsFeedKind.News, "/feed/news/topics", "/api/v1/feeds/rss_feed_items/follow_topics?limit=20&media_type=article")]
  [InlineData(NewsFeedKind.Podcasts, "/feed/podcasts/friends", "/api/v1/feeds/rss_feed_items/follow_users?limit=20&media_type=audio")]
  [InlineData(NewsFeedKind.Podcasts, "/feed/podcasts/topics", "/api/v1/feeds/rss_feed_items/follow_topics?limit=20&media_type=audio")]
  [InlineData(NewsFeedKind.Videos, "/feed/videos/friends", "/api/v1/feeds/rss_feed_items/follow_users?limit=20&media_type=video")]
  [InlineData(NewsFeedKind.Videos, "/feed/videos/topics", "/api/v1/feeds/rss_feed_items/follow_topics?limit=20&media_type=video")]
  public async Task FeedLinkRequestsTheFeedItNames(NewsFeedKind kind, string path, string request)
  {
    var handler = new FeedRequests();
    using var model = Model(handler, kind);

    model.RequestScope(NewsFeedRoute.ScopeFromPath(kind, path)!.Value);
    model.UseViewer("account");
    await model.LoadAsync(TestContext.Current.CancellationToken);

    Assert.Equal(request, Assert.Single(handler.Paths));
  }

  [Theory]
  [InlineData(NewsFeedKind.News, "/feed/news/friends", "/api/v1/rss-feed-items?limit=20&media_type=article")]
  [InlineData(NewsFeedKind.News, "/feed/news/communities", "/api/v1/rss-feed-items?limit=20&media_type=article")]
  [InlineData(NewsFeedKind.Podcasts, "/feed/podcasts/topics", "/api/v1/rss-feed-items?limit=20&media_type=audio")]
  [InlineData(NewsFeedKind.Videos, "/feed/videos/friends", "/api/v1/rss-feed-items?limit=20&media_type=video")]
  public async Task SignedOutLinkShowsThePublicFeedUntilSomeoneSignsIn(NewsFeedKind kind, string path, string request)
  {
    var handler = new FeedRequests();
    using var model = Model(handler, kind);
    var linked = NewsFeedRoute.ScopeFromPath(kind, path)!.Value;
    model.RequestScope(linked);

    model.UseViewer(null);
    await model.LoadAsync(TestContext.Current.CancellationToken);

    Assert.Equal(request, Assert.Single(handler.Paths));
    Assert.False(model.IsItemFeedPickerVisible);

    model.UseViewer("account");

    Assert.Equal(linked, model.SelectedScope);
  }

  [Fact]
  public async Task ChoosingAPublicFeedForgetsTheSignedOutRequest()
  {
    using var model = Model(new FeedRequests(), NewsFeedKind.News);
    model.RequestScope(NewsFeedScope.PeopleFeed);
    model.UseViewer(null);

    await model.SelectScopeAsync(NewsFeedScope.AllNews, TestContext.Current.CancellationToken);
    model.UseViewer("account");

    Assert.Equal(NewsFeedScope.AllNews, model.SelectedScope);
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task AnotherFeedOrAccountStartsEmptyAndIgnoresTheLateResponse(bool changesAccount)
  {
    var handler = new FeedRequests { Body = Page(hasNextPage: true) };
    using var model = Model(handler, NewsFeedKind.News);
    model.UseViewer("first");
    await model.LoadAsync(TestContext.Current.CancellationToken);
    Assert.Single(model.Items);
    handler.Hold = new TaskCompletionSource();
    var late = model.LoadMoreAsync(TestContext.Current.CancellationToken);

    if (changesAccount) model.UseViewer("second");
    else model.RequestScope(NewsFeedScope.TopicsFeed);

    Assert.Empty(model.Items);
    Assert.False(model.HasMore);
    Assert.False(model.HasError);
    handler.Hold.SetResult();
    await late;
    Assert.Empty(model.Items);
    Assert.False(model.HasMore);
  }

  [Fact]
  public async Task AnotherFeedDropsTheEarlierError()
  {
    var handler = new FeedRequests { Status = HttpStatusCode.InternalServerError };
    using var model = Model(handler, NewsFeedKind.News);
    await model.LoadAsync(TestContext.Current.CancellationToken);
    Assert.True(model.HasError);

    model.RequestScope(NewsFeedScope.PeopleFeed);

    Assert.False(model.HasError);
  }

  [Theory]
  [InlineData(NewsFeedKind.News, "article")]
  [InlineData(NewsFeedKind.Podcasts, "audio")]
  [InlineData(NewsFeedKind.Videos, "video")]
  public async Task SwitcherListsTheWebsSplitsAndLoadsTheChosenOne(NewsFeedKind kind, string mediaType)
  {
    var handler = new FeedRequests();
    using var model = Model(handler, kind);

    string[] labels = kind == NewsFeedKind.News ? ["Following", "Topics", "People", "Communities"] : ["Following", "Topics", "People"];
    Assert.Equal(labels, model.ItemFeedLabels);
    foreach (var feed in NewsItemFeed.For(kind))
    {
      await model.SelectItemFeedAsync(feed, TestContext.Current.CancellationToken);

      Assert.Equal(NewsItemFeed.For(kind).ToList().IndexOf(feed), model.SelectedItemFeedIndex);
      Assert.True(model.IsYourFeedSelected);
      Assert.Equal($"/api/v1/feeds/rss_feed_items/{feed.FeedType}?limit=20&media_type={mediaType}", handler.Paths[^1]);
    }
  }

  [Theory]
  [InlineData(NewsFeedKind.Podcasts, "/feed/podcasts", NewsFeedScope.YourPodcasts)]
  [InlineData(NewsFeedKind.Podcasts, "/feed/podcasts/sources", NewsFeedScope.YourPodcastSources)]
  [InlineData(NewsFeedKind.Podcasts, "/podcast-episodes", NewsFeedScope.AllPodcasts)]
  [InlineData(NewsFeedKind.Podcasts, "/podcasts", NewsFeedScope.AllPodcastSources)]
  [InlineData(NewsFeedKind.Podcasts, "/my/podcasts", NewsFeedScope.YourPodcastSources)]
  [InlineData(NewsFeedKind.Videos, "/feed/videos", NewsFeedScope.YourVideos)]
  [InlineData(NewsFeedKind.Videos, "/feed/videos/sources", NewsFeedScope.YourVideoSources)]
  [InlineData(NewsFeedKind.Videos, "/videos", NewsFeedScope.AllVideos)]
  [InlineData(NewsFeedKind.Videos, "/channels", NewsFeedScope.AllVideoSources)]
  [InlineData(NewsFeedKind.Videos, "/my/channels", NewsFeedScope.YourVideoSources)]
  public void OtherMediaLinksKeepTheirScope(NewsFeedKind kind, string path, NewsFeedScope scope) =>
      Assert.Equal(scope, NewsFeedRoute.ScopeFromPath(kind, path));

  [Theory]
  [InlineData(NewsFeedKind.News, "/news")]
  [InlineData(NewsFeedKind.News, "/feed/news/sources")]
  [InlineData(NewsFeedKind.Podcasts, null)]
  public void OtherLinksLeaveTheScopeAlone(NewsFeedKind kind, string? path) =>
      Assert.Null(NewsFeedRoute.ScopeFromPath(kind, path));

  private static NewsFeedsViewModel Model(FeedRequests handler, NewsFeedKind kind) =>
      new(new ApiNewsFeedService(new VouchaApiClient(
          new HttpClient(handler) { BaseAddress = new Uri("https://api.test") })), kind);

  private static string Page(bool hasNextPage) =>
      $$"""
      {
        "results": [{ "id": "item-1" }],
        "page_info": { "has_next_page": {{(hasNextPage ? "true" : "false")}}, "end_cursor": "next" },
        "rss_feed_items": {
          "item-1": {
            "id": "item-1",
            "url": { "url": "https://example.com/story" },
            "published_at": "2026-06-28T10:00:00Z",
            "rss_feed": { "id": "feed-1", "title": "Feed", "feed_type": "article" }
          }
        }
      }
      """;

  private sealed class FeedRequests : HttpMessageHandler
  {
    public string Body { get; init; } = """{"results":[],"rss_feed_items":{},"page_info":{"has_next_page":false}}""";

    public HttpStatusCode Status { get; init; } = HttpStatusCode.OK;

    public TaskCompletionSource? Hold { get; set; }

    public List<string> Paths { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      Paths.Add(request.RequestUri!.PathAndQuery);
      if (Hold is { } hold) await hold.Task;
      return new HttpResponseMessage(Status) { Content = new StringContent(Body) };
    }
  }
}
