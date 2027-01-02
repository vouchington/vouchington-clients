using System.Net;
using System.Text.Json;
using Voucha.Client.Core.Analytics;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Communities;
using Voucha.Client.Core.Content;
using Voucha.Client.Core.NewsFeeds;
using Voucha.Client.Core.Search;
using Xunit;

namespace Voucha.Client.Core.Tests.Analytics;

public sealed class SessionProductSurfaceAnalyticsTests
{
  [Fact]
  public async Task FilterBatchContainsOnlySelectionsAndTruncatesByUnicodeScalar()
  {
    var handler = new RecordingHandler();
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var flush = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var analytics = new SessionProductSurfaceAnalytics(new VouchaApiClient(http), SignedInSession(),
        token => flush.Task.WaitAsync(token));
    var limit = new string('x', 499) + "🚲";
    analytics.RecordFilter(ReaderFilter.Feed(NewsFeedKind.Podcasts, NewsItemFeed.Topics));
    analytics.RecordFilter(ReaderFilter.HackerNews(true, NewsFeedKind.News));
    analytics.RecordFilter(ReaderFilter.HackerNews(false));
    analytics.RecordFilter(ReaderFilter.CommunitySort(CommunityBrowseSort.Members));
    analytics.RecordFilter(ReaderFilter.CommunitySort(CommunityBrowseSort.Name));
    analytics.RecordFilter(ReaderFilter.CommunitySort(CommunityBrowseSort.Discovery));
    analytics.RecordFilter(ReaderFilter.PostSort(true));
    analytics.RecordFilter(ReaderFilter.Mapping(TopHashtagMapping.Linked));
    analytics.RecordFilter(ReaderFilter.Provider(FediverseProvider.Mastodon));
    analytics.RecordFilter(ReaderFilter.SourceType(NewsFeedSourceType.Video));
    foreach (var tab in Enum.GetValues<CommandTab>()) analytics.RecordFilter(ReaderFilter.Command(tab));
    analytics.RecordFilter(ReaderFilter.PostFeed("follow_users"));
    analytics.RecordFilter(ReaderFilter.PostRange(limit + "tail"));
    analytics.RecordFilter(ReaderFilter.PostRange(""));
    flush.SetResult();
    await analytics.LastDispatch.WaitAsync(TestContext.Current.CancellationToken);

    using var body = JsonDocument.Parse(Assert.Single(handler.Bodies)!);
    var filters = body.RootElement.GetProperty("events").EnumerateArray().Select(item =>
    {
      Assert.Equal(4, item.EnumerateObject().Count());
      Assert.Equal("filter", item.GetProperty("type").GetString());
      return (item.GetProperty("search_kind").GetString(), item.GetProperty("filter_name").GetString(),
          item.GetProperty("filter_value").GetString());
    });
    Assert.Equal([("podcast-episodes", "feed_type", "follow_topics"), ("news", "hacker_news", "1"),
        ("posts", "hacker_news", "0"), ("communities", "sort", "members"), ("communities", "sort", "name"),
        ("communities", "sort", "discovery"), ("posts", "sort", "hot"), ("top-hashtags", "mapping", "linked"),
        ("fediverse", "provider", "mastodon"), ("sources", "feed_type", "video"),
        ("command", "tab", "all"), ("command", "tab", "people"), ("command", "tab", "sources"),
        ("command", "tab", "lists"), ("command", "tab", "domains"),
        ("posts", "feed_type", "follow_users"), ("posts", "time_range", limit)], filters);
  }

  [Fact]
  public async Task VisitAndClickUseTheSessionClientAndAFailedBatchIsNotRetried()
  {
    var handler = new RecordingHandler { Status = HttpStatusCode.InternalServerError };
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var analytics = new SessionProductSurfaceAnalytics(new VouchaApiClient(http), SignedInSession());

    analytics.RecordLandingPageVisit(Page);
    await analytics.LastDispatch;
    analytics.RecordLandingPageClick(Page, new LandingPageClickSignal(Item, Member));
    await analytics.LastDispatch;
    analytics.RecordLandingPageClick(Page, new LandingPageClickSignal(Item));
    await analytics.LastDispatch;

    Assert.Equal(["/api/v1/events", "/api/v1/events", "/api/v1/events"], handler.Paths);
    Assert.All(handler.Methods, method => Assert.Equal(HttpMethod.Post, method));
    Assert.All(handler.Authorization, Assert.Null);
    using var visit = JsonDocument.Parse(handler.Bodies[0]!);
    var page = Assert.Single(visit.RootElement.GetProperty("events").EnumerateArray());
    Assert.Equal("page_view", page.GetProperty("type").GetString());
    Assert.Equal("landing_page", page.GetProperty("page_kind").GetString());
    Assert.Equal(Page, page.GetProperty("page_id").GetString());
    using var click = JsonDocument.Parse(handler.Bodies[1]!);
    var target = Assert.Single(click.RootElement.GetProperty("events").EnumerateArray());
    Assert.Equal("click", target.GetProperty("type").GetString());
    Assert.Equal("item", target.GetProperty("target_kind").GetString());
    Assert.Equal(Item, target.GetProperty("target_id").GetString());
    Assert.Equal(Member, target.GetProperty("group_member_id").GetString());
    using var direct = JsonDocument.Parse(handler.Bodies[2]!);
    Assert.False(direct.RootElement.GetProperty("events")[0].TryGetProperty("group_member_id", out _));
  }

  private const string Page = "00000000-0000-7000-8000-000000000001";
  private const string Item = "00000000-0000-7000-8000-000000000002";
  private const string Member = "00000000-0000-7000-8000-000000000003";
  private const string Feed = "00000000-0000-7000-8000-000000000004";

  [Fact]
  public async Task SignedOutSessionDoesNotSendVisitClickOrRssSignals()
  {
    var handler = new RecordingHandler();
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var analytics = new SessionProductSurfaceAnalytics(new VouchaApiClient(http), new AnonymousSessionStore());

    analytics.RecordLandingPageVisit(Page);
    await analytics.LastDispatch;
    analytics.RecordLandingPageClick(Page, new LandingPageClickSignal(Item));
    await analytics.LastDispatch;
    analytics.RecordRssFeedView(Feed);
    await analytics.LastDispatch;
    analytics.RecordRssFeedItemView(Item);
    await analytics.LastDispatch;

    Assert.Empty(handler.Paths);
  }

  [Fact]
  public async Task ASignInAfterConstructionSendsTheNextSignal()
  {
    var handler = new RecordingHandler();
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var session = new MutableSessionStore();
    var analytics = new SessionProductSurfaceAnalytics(new VouchaApiClient(http), session);

    analytics.RecordLandingPageVisit(Page);
    await analytics.LastDispatch;
    Assert.Empty(handler.Paths);

    session.Current = new SessionSnapshot(new User("account-1", "ada"));
    analytics.RecordRssFeedView(Feed);
    await analytics.LastDispatch;

    Assert.Equal(["/api/v1/events"], handler.Paths);
  }

  [Fact]
  public async Task RssAndLandingEventsShareOneBatchDespiteMalformedSiblingAndPartialAcceptance()
  {
    var handler = new RecordingHandler();
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var flush = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var analytics = new SessionProductSurfaceAnalytics(new VouchaApiClient(http), SignedInSession(), token => flush.Task.WaitAsync(token));

    analytics.RecordRssFeedView(Feed);
    analytics.RecordLandingPageClick(Page, new(Item, "invalid"));
    analytics.RecordRssFeedItemView(Item);
    analytics.RecordLandingPageClick(Page, new(Item));
    analytics.RecordLandingPageVisit("https://unsafe.invalid");
    flush.SetResult();
    await analytics.LastDispatch.WaitAsync(TestContext.Current.CancellationToken);

    Assert.Equal("/api/v1/events", Assert.Single(handler.Paths));
    Assert.Equal(HttpMethod.Post, Assert.Single(handler.Methods));
    using var body = JsonDocument.Parse(Assert.Single(handler.Bodies)!);
    var events = body.RootElement.GetProperty("events");
    Assert.Equal(["rss_feed", "rss_feed_item", "landing_page"], events.EnumerateArray().Select(item => item.GetProperty("page_kind").GetString()));
    Assert.Equal([Feed, Item, Page], events.EnumerateArray().Select(item => item.GetProperty("page_id").GetString()));
    Assert.Equal(["page_view", "page_view", "click"], events.EnumerateArray().Select(item => item.GetProperty("type").GetString()));
  }

  [Theory]
  [InlineData("Sec-GPC")]
  [InlineData("x-voucha-gpc")]
  public async Task PrivacyControlDropsPendingAndNewActivity(string header)
  {
    var handler = new RecordingHandler();
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var flush = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var analytics = new SessionProductSurfaceAnalytics(new VouchaApiClient(http), SignedInSession(), token => flush.Task.WaitAsync(token));
    analytics.RecordRssFeedView(Feed);
    http.DefaultRequestHeaders.Add(header, "1");
    flush.SetResult();
    await analytics.LastDispatch.WaitAsync(TestContext.Current.CancellationToken);
    analytics.RecordRssFeedItemView(Item);
    await analytics.LastDispatch.WaitAsync(TestContext.Current.CancellationToken);
    Assert.Empty(handler.Paths);
  }

  [Fact]
  public async Task ReaderLinksExcludeTheConfiguredWebHostAlongsideDefaultAndApiHosts()
  {
    var config = new AppConfig(new Uri("https://api.test"), WebBaseUrl: new Uri("https://web.test"));
    var handler = new RecordingHandler();
    using var http = new HttpClient(handler) { BaseAddress = config.ApiBaseUrl };
    var analytics = new SessionProductSurfaceAnalytics(new VouchaApiClient(http), SignedInSession(), config);
    foreach (var address in new[] { "https://WEB.test/news", "https://api.test/home", "https://voucha.ai/news" })
      analytics.RecordReaderClick(ReaderClick.Article(Page), new Uri(address));
    await analytics.LastDispatch.WaitAsync(TestContext.Current.CancellationToken);
    Assert.Empty(handler.Paths);

    analytics.RecordReaderClick(ReaderClick.Article(Item), new Uri("https://publisher.web.test/story"));
    await analytics.LastDispatch.WaitAsync(TestContext.Current.CancellationToken);
    Assert.Equal("/api/v1/events", Assert.Single(handler.Paths));
    using var body = JsonDocument.Parse(Assert.Single(handler.Bodies)!);
    var entry = Assert.Single(body.RootElement.GetProperty("events").EnumerateArray());
    Assert.Equal(Item, entry.GetProperty("page_id").GetString());
    Assert.Equal("article_url", entry.GetProperty("target_kind").GetString());
  }

  [Fact]
  public async Task ReaderLinksCoalesceWithViewsAndOnlySendIdsForValidSiblings()
  {
    var handler = new RecordingHandler();
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var flush = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var analytics = new SessionProductSurfaceAnalytics(new VouchaApiClient(http), SignedInSession(), token => flush.Task.WaitAsync(token));
    var outside = new Uri("https://publisher.example/story?private=value");
    var story = new Uri("https://news.ycombinator.com/item?id=123");
    analytics.RecordRssFeedItemView(Item);
    analytics.RecordReaderClick(ReaderClick.Article(Item), outside);
    analytics.RecordReaderClick(ReaderClick.Article("bad"), outside);
    foreach (var address in new[] { "https://api.test/local", "https://voucha.ai/news", "mailto:test@example.com" })
      analytics.RecordReaderClick(ReaderClick.Article(Item), new Uri(address));
    foreach (var invalid in new[] { -1L, 0, 1_000_000_000_000_000 })
      analytics.RecordReaderClick(ReaderClick.PostReference(Page, invalid), story);
    analytics.RecordReaderClick(ReaderClick.PostSource(Page, null), outside);
    analytics.RecordReaderClick(ReaderClick.PostSource(Page, "bad"), outside);
    analytics.RecordReaderClick(ReaderClick.ArticleReference(Item, 123), story);
    var embed = UrlEmbedPreviews.From(new UrlEmbed(MediaType: "article", RssFeedItemId: Item));
    Assert.Null(UrlEmbedPreviews.From(new UrlEmbed(MediaType: "video", RssFeedItemId: Item)).ArticleItemId);
    analytics.RecordReaderClick(ReaderClick.PostSource(Page, embed.ArticleItemId), outside);
    analytics.RecordReaderClick(ReaderClick.PostReference(Page, 999_999_999_999_999), story);
    Assert.Empty(handler.Paths);
    flush.SetResult();
    await analytics.LastDispatch.WaitAsync(TestContext.Current.CancellationToken);

    Assert.Equal("/api/v1/events", Assert.Single(handler.Paths));
    Assert.Equal(HttpMethod.Post, Assert.Single(handler.Methods));
    using var body = JsonDocument.Parse(Assert.Single(handler.Bodies)!);
    var events = body.RootElement.GetProperty("events");
    Assert.Equal("page_view", events[0].GetProperty("type").GetString());
    var clicks = events.EnumerateArray().Skip(1).ToArray();
    Assert.Equal(["article_url", "hacker_news", "rss_feed_item", "hacker_news"],
        clicks.Select(entry => entry.GetProperty("target_kind").GetString()));
    Assert.Equal([Item, Item, Page, Page], clicks.Select(entry => entry.GetProperty("page_id").GetString()));
    Assert.Equal(["rss_feed_item", "rss_feed_item", "post", "post"], clicks.Select(entry => entry.GetProperty("page_kind").GetString()));
    Assert.False(clicks[0].TryGetProperty("target_id", out _));
    Assert.Equal(["123", Item, "999999999999999"], clicks.Skip(1).Select(entry => entry.GetProperty("target_id").GetString()));
    Assert.All(clicks, entry =>
    {
      Assert.Equal("click", entry.GetProperty("type").GetString());
      Assert.Equal(entry.TryGetProperty("target_id", out _) ? 5 : 4, entry.EnumerateObject().Count());
    });
  }

  [Fact]
  public async Task OnlyFirstPlayingStatePerSourceJoinsTheExistingEventsBatch()
  {
    var handler = new RecordingHandler();
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var flush = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var analytics = new SessionProductSurfaceAnalytics(new VouchaApiClient(http), SignedInSession(), token => flush.Task.WaitAsync(token));
    var replaced = Assert.IsType<PlaybackObservation>(analytics.ObservePlayback("rss_feed_item", Feed));
    replaced.StateChanged("Buffering");
    replaced.Cancel();
    replaced.StateChanged("Playing");
    var failed = Assert.IsType<PlaybackObservation>(analytics.ObservePlayback("post", Page));
    failed.StateChanged("Failed");
    failed.StateChanged("Playing");
    var episode = Assert.IsType<PlaybackObservation>(analytics.ObservePlayback("rss_feed_item", Item));
    episode.StateChanged("Opening");
    episode.StateChanged("Paused");
    Assert.True(analytics.LastDispatch.IsCompleted);
    analytics.RecordRssFeedItemView(Item);
    foreach (var state in new[] { "Playing", "Paused", "Playing", "Buffering", "Playing", "Stopped", "Playing" })
      episode.StateChanged(state);
    analytics.ObservePlayback("rss_feed_item", Feed)!.StateChanged("Playing");
    analytics.ObservePlayback("post", Page)!.StateChanged("Playing");
    flush.SetResult();
    await analytics.LastDispatch.WaitAsync(TestContext.Current.CancellationToken);

    Assert.Equal("/api/v1/events", Assert.Single(handler.Paths));
    Assert.Equal(HttpMethod.Post, Assert.Single(handler.Methods));
    using var body = JsonDocument.Parse(Assert.Single(handler.Bodies)!);
    var events = body.RootElement.GetProperty("events");
    Assert.Equal("page_view", events[0].GetProperty("type").GetString());
    var plays = events.EnumerateArray().Skip(1).ToArray();
    Assert.Equal([Item, Feed, Page], plays.Select(item => item.GetProperty("target_id").GetString()));
    Assert.Equal(["rss_feed_item", "rss_feed_item", "post"], plays.Select(item => item.GetProperty("target_kind").GetString()));
    Assert.All(plays, item =>
    {
      Assert.Equal(3, item.EnumerateObject().Count());
      Assert.Equal("play", item.GetProperty("type").GetString());
    });
  }

  [Fact]
  public async Task OpenAndFirstPlayRequireValidTargetAndUnchangedMemberEpochAndPrivacy()
  {
    var handler = new RecordingHandler();
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var session = new MutableSessionStore();
    var analytics = new SessionProductSurfaceAnalytics(new VouchaApiClient(http), session);
    Assert.Null(analytics.ObservePlayback("post", Page));
    session.Current = SignedInSession().Current;
    Assert.Null(analytics.ObservePlayback("rss_feed", Feed));
    Assert.Null(analytics.ObservePlayback("post", "missing"));
    var open = Assert.IsType<Action>(analytics.PrepareItemOpen(Item));
    var previous = analytics.ObservePlayback("post", Page);
    session.Current = session.Current with { NativeSessionEpoch = 2 };
    open();
    previous!.StateChanged("Playing");
    var currentOpen = Assert.IsType<Action>(analytics.PrepareItemOpen(Item));
    var current = analytics.ObservePlayback("post", Page);
    http.DefaultRequestHeaders.Add("Sec-GPC", "1");
    Assert.Null(analytics.ObservePlayback("post", Page));
    Assert.Null(analytics.PrepareItemOpen(Item));
    currentOpen();
    current!.StateChanged("Playing");
    http.DefaultRequestHeaders.Remove("Sec-GPC");
    current.StateChanged("Playing");
    await analytics.LastDispatch.WaitAsync(TestContext.Current.CancellationToken);
    Assert.Empty(handler.Paths);
  }

  private static ISessionStore SignedInSession() =>
      new FixedSessionStore(new SessionSnapshot(new User("account-1", "ada")));

  private sealed class MutableSessionStore : ISessionStore
  {
    public event EventHandler<SessionChangedEventArgs>? SessionChanged
    {
      add { }
      remove { }
    }

    public SessionSnapshot Current { get; set; } = SessionSnapshot.Anonymous;

    public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task SignOutAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
  }

  private sealed class FixedSessionStore(SessionSnapshot snapshot) : ISessionStore
  {
    public event EventHandler<SessionChangedEventArgs>? SessionChanged
    {
      add { }
      remove { }
    }

    public SessionSnapshot Current { get; } = snapshot;

    public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task SignOutAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
  }

  internal sealed class RecordingHandler : HttpMessageHandler
  {
    public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;

    public List<string> Paths { get; } = [];

    public List<HttpMethod> Methods { get; } = [];

    public List<string?> Bodies { get; } = [];

    public List<string?> Authorization { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
      Paths.Add(request.RequestUri!.AbsolutePath);
      Methods.Add(request.Method);
      Authorization.Add(request.Headers.Authorization?.ToString());
      Bodies.Add(request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken));
      return new HttpResponseMessage(Status)
      {
        Content = new StringContent("""{"accepted":2,"rejected":1}""")
      };
    }
  }
}
