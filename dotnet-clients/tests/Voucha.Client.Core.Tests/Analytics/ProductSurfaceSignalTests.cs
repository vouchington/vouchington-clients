using System.Text.Json;
using Voucha.Client.Core.Analytics;
using Voucha.Client.Core.LandingPages;
using Voucha.Client.Core.Tests.LandingPages;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.NewsFeeds;
using Voucha.Client.Core.Support;
using Voucha.Client.Core.Topics;
using Xunit;

namespace Voucha.Client.Core.Tests.Analytics;

public sealed class ProductSurfaceSignalTests
{
  [Theory]
  [InlineData(EntityPage.Post, "post")]
  [InlineData(EntityPage.User, "user")]
  public async Task MountedVisitCountsViewerSwitchButIgnoresRefreshAndUnfinishedLoads(EntityPage page, string kind)
  {
    const string id = "00000000-0000-7000-8000-000000000001";
    var session = new PublicLandingSession();
    using var handler = new SessionProductSurfaceAnalyticsTests.RecordingHandler();
    using var http = new HttpClient(handler) { BaseAddress = new("https://api.test") };
    var signals = new SessionProductSurfaceAnalytics(new VouchaApiClient(http), session, _ => Task.CompletedTask);
    var visit = new VisibleEntityVisit();
    var token = TestContext.Current.CancellationToken;
    var initial = session.Current;
    var loaded = visit.Prepare(session, signals, page)!;
    session.Set("viewer-1", "renamed");
    Assert.NotNull(visit.Prepare(session, signals, page, initial));
    loaded(id);
    await signals.LastDispatch.WaitAsync(token);
    session.Set("viewer-1");
    visit.Prepare(session, signals, page)!(id);
    Assert.Single(handler.Bodies);
    var late = visit.Prepare(session, signals, page)!;
    session.Set("viewer-2");
    Assert.Null(visit.Prepare(session, signals, page, initial));
    late(id);
    Assert.NotNull(visit.Prepare(session, signals, page));
    Assert.Single(handler.Bodies);
    visit.Prepare(session, signals, page)!(id);
    await signals.LastDispatch.WaitAsync(token);
    Assert.Equal(2, handler.Bodies.Count);
    visit.Reset();
    visit.Prepare(session, signals, page)!(id);
    await signals.LastDispatch.WaitAsync(token);
    Assert.Equal(3, handler.Bodies.Count);
    session.Set(null);
    Assert.Null(visit.Prepare(session, signals, page));
    Assert.All(handler.Bodies, payload =>
    {
      using var document = JsonDocument.Parse(payload!);
      var row = Assert.Single(document.RootElement.GetProperty("events").EnumerateArray());
      Assert.Equal(kind, row.GetProperty("page_kind").GetString());
      Assert.Equal(id, row.GetProperty("page_id").GetString());
    });
  }

  [Fact]
  public async Task EntityVisitsUseResolvedIdsAndDropStaleOrAnonymousLoads()
  {
    const string id = "00000000-0000-7000-8000-000000000001";
    var session = new PublicLandingSession();
    var handler = new SessionProductSurfaceAnalyticsTests.RecordingHandler();
    using var http = new HttpClient(handler) { BaseAddress = new("https://api.test") };
    var flush = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var signals = new SessionProductSurfaceAnalytics(new VouchaApiClient(http), session, token => flush.Task.WaitAsync(token));
    var stale = Assert.IsType<Action<string>>(signals.PrepareEntityVisit(EntityPage.User));
    session.Set(null);
    Assert.Null(signals.PrepareEntityVisit(EntityPage.Post));
    session.Set("next");
    stale(id);
    signals.PrepareEntityVisit(EntityPage.Post)!("private-slug");
    using var topic = new TopicDetailViewModel(new TopicService("topic", []), productSignals: signals);
    await topic.LoadAsync(id, TestContext.Current.CancellationToken);
    await topic.LoadAsync(id, TestContext.Current.CancellationToken);
    signals.PrepareEntityVisit(EntityPage.Post)!(id);
    signals.PrepareEntityVisit(EntityPage.User)!(id);
    flush.SetResult();
    await signals.LastDispatch.WaitAsync(TestContext.Current.CancellationToken);
    using var body = JsonDocument.Parse(Assert.Single(handler.Bodies)!);
    var rows = body.RootElement.GetProperty("events").EnumerateArray().ToArray();
    Assert.Equal(["topic", "post", "user"], rows.Select(row => row.GetProperty("page_kind").GetString()));
    Assert.All(rows, row =>
    {
      Assert.Equal(3, row.EnumerateObject().Count());
      Assert.Equal("page_view", row.GetProperty("type").GetString());
      Assert.Equal(id, row.GetProperty("page_id").GetString());
    });
  }

  [Fact]
  public async Task FeedArticleAndLandingActionsReachTheSessionTransportInOneBatch()
  {
    const string feed = "00000000-0000-7000-8000-000000000001";
    const string item = "00000000-0000-7000-8000-000000000002";
    const string page = "00000000-0000-7000-8000-000000000003";
    const string target = "00000000-0000-7000-8000-000000000004";
    var session = new PublicLandingSession();
    var handler = new SessionProductSurfaceAnalyticsTests.RecordingHandler();
    using var http = new HttpClient(handler) { BaseAddress = new("https://api.test") };
    var flush = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var signals = new SessionProductSurfaceAnalytics(new VouchaApiClient(http), session, token => flush.Task.WaitAsync(token));
    using var source = new TopicDetailViewModel(
        new TopicService("rss_feed", new Dictionary<string, string> { ["rewards"] = feed }), productSignals: signals);
    using var article = new RssFeedItemDetailViewModel(new FailingItems(), item, NewsFeedItemKind.Article, productSignals: signals);
    var json = PublicLandingPageTestData.PublicUnitJson()
        .Replace("landing-page-1", page, StringComparison.Ordinal)
        .Replace("item-review-1", target, StringComparison.Ordinal);
    var data = JsonSerializer.Deserialize<PublicLandingPageResponse>(json, VouchaApiJson.Options)!;
    using var landing = new PublicLandingPageViewModel(_ => Task.FromResult(data), session, signals);
    var cancellation = TestContext.Current.CancellationToken;
    await source.LoadAsync("rewards", cancellation);
    await article.LoadAsync(cancellation);
    await landing.ActivateAsync(cancellation);
    Assert.Equal("best-travel-card", landing.ActivateItem(target)?.ReviewIdOrSlug);
    Assert.Empty(handler.Paths);
    flush.SetResult();
    await signals.LastDispatch.WaitAsync(cancellation);
    Assert.Equal("/api/v1/events", Assert.Single(handler.Paths));
    using var body = JsonDocument.Parse(Assert.Single(handler.Bodies)!);
    var events = body.RootElement.GetProperty("events");
    Assert.Equal([feed, item, page, page], events.EnumerateArray().Select(entry => entry.GetProperty("page_id").GetString()));
    Assert.Equal(target, events[3].GetProperty("target_id").GetString());
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task OnlyMatchingActiveRssDetailsCanOpenWithinTheOriginalSession(bool replaceMember)
  {
    const string item = "00000000-0000-7000-8000-000000000002";
    var token = TestContext.Current.CancellationToken;
    var session = new PublicLandingSession();
    var handler = new SessionProductSurfaceAnalyticsTests.RecordingHandler();
    using var http = new HttpClient(handler) { BaseAddress = new("https://api.test") };
    var signals = new SessionProductSurfaceAnalytics(new VouchaApiClient(http), session);
    var service = new HeldItems();
    using var model = new RssFeedItemDetailViewModel(service, item, NewsFeedItemKind.Article, productSignals: signals);
    var late = model.LoadAsync(token);
    await signals.LastDispatch.WaitAsync(token);
    model.Deactivate();
    service.Release.SetResult();
    await late;
    Assert.False(model.HasDetail);
    service.Id = "00000000-0000-7000-8000-000000000003";
    await model.LoadAsync(token);
    await signals.LastDispatch.WaitAsync(token);
    Assert.Single(handler.Bodies);

    service.Id = item;
    service.Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
    var current = model.LoadAsync(token);
    if (replaceMember) session.Set("next");
    service.Release.SetResult();
    await current;
    await model.LoadAsync(token);
    await signals.LastDispatch.WaitAsync(token);
    Assert.Equal(replaceMember ? 1 : 2, handler.Bodies.Count);
    if (!replaceMember)
    {
      using var json = JsonDocument.Parse(handler.Bodies[1]!);
      var opened = Assert.Single(json.RootElement.GetProperty("events").EnumerateArray());
      Assert.Equal("open", opened.GetProperty("type").GetString());
      Assert.Equal(item, opened.GetProperty("target_id").GetString());
      Assert.Equal(3, opened.EnumerateObject().Count());
    }
  }

  private sealed class HeldItems : IRssFeedItemDetailService
  {
    public TaskCompletionSource Release { get; set; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public string? Id { get; set; }

    public async Task<RssFeedItemDetail> FetchAsync(string itemId, NewsFeedItemKind kind, CancellationToken cancellationToken = default)
    {
      await Release.Task.WaitAsync(cancellationToken);
      return new(new NewsFeedItem(Id ?? itemId, "Title", "Source", "Summary", null, DateTimeOffset.UnixEpoch, kind), null);
    }
  }

  [Fact]
  public async Task RssFeedTopicRecordsOneViewAndAReloadDoesNotRepeatIt()
  {
    var signals = new RecordingSignals();
    var viewModel = new TopicDetailViewModel(
        new TopicService("rss_feed", new Dictionary<string, string> { ["rewards"] = "feed-1" }),
        productSignals: signals);

    await viewModel.LoadAsync("rewards", TestContext.Current.CancellationToken);
    await viewModel.LoadAsync("rewards", TestContext.Current.CancellationToken);

    Assert.Equal(["feed-1"], signals.FeedViews);
    Assert.Equal(LoadState.Loaded, viewModel.State);
  }

  [Fact]
  public async Task ADifferentRssFeedOnTheSamePageRecordsItsOwnView()
  {
    var signals = new RecordingSignals();
    var viewModel = new TopicDetailViewModel(
        new TopicService("rss_feed", new Dictionary<string, string> { ["rewards"] = "feed-1", ["other"] = "feed-2" }),
        productSignals: signals);

    await viewModel.LoadAsync("rewards", TestContext.Current.CancellationToken);
    await viewModel.LoadAsync("other", TestContext.Current.CancellationToken);

    Assert.Equal(["feed-1", "feed-2"], signals.FeedViews);
  }

  [Fact]
  public async Task ReturningToAnEarlierRssFeedRecordsAnotherVisit()
  {
    var signals = new RecordingSignals();
    var viewModel = new TopicDetailViewModel(
        new TopicService("rss_feed", new Dictionary<string, string> { ["rewards"] = "feed-1", ["other"] = "feed-2" }),
        productSignals: signals);

    await viewModel.LoadAsync("rewards", TestContext.Current.CancellationToken);
    await viewModel.LoadAsync("other", TestContext.Current.CancellationToken);
    await viewModel.LoadAsync("rewards", TestContext.Current.CancellationToken);

    Assert.Equal(["feed-1", "feed-2", "feed-1"], signals.FeedViews);
  }

  [Fact]
  public async Task NonRssTopicAndAFediverseLoadDoNotRecordAFeedView()
  {
    var signals = new RecordingSignals();
    var topic = new TopicDetailViewModel(new TopicService("topic", []), productSignals: signals);
    var fediverse = new TopicDetailViewModel(
        new TopicService("rss_feed", new Dictionary<string, string> { ["rewards"] = "feed-1" }),
        productSignals: signals);

    await topic.LoadAsync("cities", TestContext.Current.CancellationToken);
    await fediverse.LoadAsync("rewards", followSource: false, TestContext.Current.CancellationToken);

    Assert.Empty(signals.FeedViews);
    Assert.Equal(LoadState.Loaded, topic.State);
    Assert.Equal(LoadState.Loaded, fediverse.State);
  }

  [Fact]
  public async Task RssTopicWithoutAFeedDoesNotRecordAView()
  {
    var signals = new RecordingSignals();
    var viewModel = new TopicDetailViewModel(new TopicService("rss_feed", []), productSignals: signals);

    await viewModel.LoadAsync("rewards", TestContext.Current.CancellationToken);

    Assert.Empty(signals.FeedViews);
    Assert.Equal(LoadState.Loaded, viewModel.State);
  }

  [Fact]
  public async Task RssItemRecordsOneViewWhenTheFetchFailsAndARetryDoesNotRepeatIt()
  {
    var signals = new RecordingSignals();
    var items = new FailingItems();
    var viewModel = new RssFeedItemDetailViewModel(items, "item-1", NewsFeedItemKind.Article, productSignals: signals);

    await viewModel.LoadAsync(TestContext.Current.CancellationToken);
    await viewModel.LoadAsync(TestContext.Current.CancellationToken);

    Assert.Equal(["item-1"], signals.ItemViews);
    Assert.Equal(2, items.Calls);
    Assert.True(viewModel.HasError);
  }

  [Fact]
  public async Task ReactivatingTheSameFeedRecordsAnotherVisitButRefreshDoesNot()
  {
    var signals = new RecordingSignals();
    using var model = new TopicDetailViewModel(
        new TopicService("rss_feed", new Dictionary<string, string> { ["rewards"] = "feed-1" }),
        productSignals: signals);
    await model.LoadAsync("rewards", TestContext.Current.CancellationToken);
    model.Deactivate();
    await model.LoadAsync("rewards", TestContext.Current.CancellationToken);
    Assert.Single(signals.FeedViews);
    model.Activate();
    model.Activate();
    await model.LoadAsync("rewards", TestContext.Current.CancellationToken);
    await model.LoadAsync("rewards", TestContext.Current.CancellationToken);
    Assert.Equal(["feed-1", "feed-1"], signals.FeedViews);
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task AFeedLoadCompletingAfterCancellationOrDisappearanceDoesNotRecord(bool cancel)
  {
    var signals = new RecordingSignals();
    var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
    using var model = new TopicDetailViewModel(
        new TopicService("rss_feed", new Dictionary<string, string> { ["rewards"] = "feed-1" }, gate.Task),
        productSignals: signals);
    var pending = model.LoadAsync("rewards", cancellation.Token);
    if (cancel) cancellation.Cancel();
    else
    {
      model.Deactivate();
      model.Activate();
    }
    gate.SetResult();
    await pending;
    Assert.Empty(signals.FeedViews);
    Assert.Null(model.SourceRssFeedId);
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task ReplacementActivationFinishesWhileOldTopicOrSourceLoadCannotRecord(bool pendingTopic)
  {
    var signals = new RecordingSignals();
    var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    using var model = new TopicDetailViewModel(
        new TopicService("rss_feed", new Dictionary<string, string> { ["rewards"] = "feed-1" },
            feedGate: pendingTopic ? null : gate.Task, topicGate: pendingTopic ? gate.Task : null),
        productSignals: signals);
    var staleLoad = model.LoadAsync("rewards", TestContext.Current.CancellationToken);
    Assert.Equal(LoadState.Loading, model.State);
    model.Deactivate();
    Assert.Equal(LoadState.Idle, model.State);
    model.Activate();
    await model.LoadAsync("rewards", TestContext.Current.CancellationToken);
    Assert.Equal(LoadState.Loaded, model.State);
    Assert.Single(signals.FeedViews);
    gate.SetResult();
    await staleLoad;
    Assert.Equal(LoadState.Loaded, model.State);
    Assert.Single(signals.FeedViews);
  }

  private sealed class RecordingSignals : IProductSurfaceAnalytics
  {
    public List<string> FeedViews { get; } = [];

    public List<string> ItemViews { get; } = [];

    public Action<string>? PrepareEntityVisit(EntityPage page) => null;
    public void RecordLandingPageVisit(string landingPageId) =>
        throw new NotSupportedException();

    public void RecordLandingPageClick(string landingPageId, LandingPageClickSignal signal) =>
        throw new NotSupportedException();

    public void RecordRssFeedView(string rssFeedId) => FeedViews.Add(rssFeedId);

    public void RecordFilter(ReaderFilter filter) => throw new NotSupportedException();
    public Action? PrepareItemOpen(string itemId) => null;
    public Action? PrepareItemButtonClose(string itemId) => null;
    public PlaybackObservation? ObservePlayback(string targetKind, string targetId) => throw new NotSupportedException();
    public void RecordReaderClick(ReaderClick click, Uri destination) => throw new NotSupportedException();

    public void RecordRssFeedItemView(string itemId) => ItemViews.Add(itemId);
  }

  private sealed class FailingItems : IRssFeedItemDetailService
  {
    public int Calls { get; private set; }

    public Task<RssFeedItemDetail> FetchAsync(
        string itemId,
        NewsFeedItemKind kind,
        CancellationToken cancellationToken = default)
    {
      Calls++;
      throw new InvalidOperationException("unavailable");
    }
  }

  private sealed class TopicService(string topicType, Dictionary<string, string> feeds, Task? feedGate = null, Task? topicGate = null) : ITopicsService
  {
    private int topicCalls;
    private int feedCalls;

    public async Task<TopicResponse> FetchTopicAsync(string topicIdOrSlug, CancellationToken cancellationToken = default)
    {
      if (++topicCalls == 1 && topicGate is not null) await topicGate;
      return new TopicResponse(new Topic(topicIdOrSlug, topicIdOrSlug, topicIdOrSlug, topicType));
    }

    public async Task<RssFeedsResponse> FetchRssFeedsForTopicAsync(
        string topicId,
        RssFeedEnabledFilter? enabled = null,
        CancellationToken cancellationToken = default)
    {
      if (++feedCalls == 1 && feedGate is not null) await feedGate;
      IReadOnlyList<RssFeedSource> results = feeds.TryGetValue(topicId, out var feedId)
          ? [Feed(feedId)]
          : [];
      return new RssFeedsResponse(results, new PageInfo(null, false, null));
    }

    private static RssFeedSource Feed(string feedId) =>
        new(feedId, feedId, NewsFeedSourceType.Article, new RssFeedUrl(new Uri("https://example.com/rss")), null, new RssFeedHostname("example.com"));

    public Task<TopicSearchResponse> SearchAsync(string query, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<TopicMutationResponse> CreateTopicAsync(CreateTopicRequest request, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<TopicMutationResponse> UpdateTopicAsync(string topicIdOrSlug, UpdateTopicBody body, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task FollowTopicAsync(string topicId, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task UnfollowTopicAsync(string topicId, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task FollowSourceAsync(string rssFeedId, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task UnfollowSourceAsync(string rssFeedId, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task UpdateSourceAsync(string rssFeedId, UpdateRssFeedBody body, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<ListResponse<TopicAlias>> FetchTopicAliasesAsync(string topicId, string? after = null, int? limit = null, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<ListResponse<TopicAdditionalHostname>> FetchTopicAdditionalHostnamesAsync(string topicId, string? after = null, int? limit = null, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task CreateTopicAliasesAsync(string topicId, CreateTopicAliasesBody body, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task DeleteTopicAliasAsync(string topicId, string aliasId, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<TopicAdditionalHostnameResponse> CreateTopicAdditionalHostnameAsync(string topicId, string hostname, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task DeleteTopicAdditionalHostnameAsync(string topicId, string hostnameId, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<TopicMergeResponse> MergeTopicAliasesAsync(string sourceTopicId, string destinationIdOrSlug, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();
  }
}
