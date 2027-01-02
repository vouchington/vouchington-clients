using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.HackerNews;
using Voucha.Client.Core.NewsFeeds;
using Voucha.Client.Core.Pagination;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.Core.Tests.NewsFeeds;

public sealed class NewsUnreadFilterTests
{
  private static CancellationToken Token => TestContext.Current.CancellationToken;

  [Theory]
  [InlineData(NewsFeedScope.TopicsFeed, "/api/v1/feeds/rss_feed_items/follow_topics", "article")]
  [InlineData(NewsFeedScope.PeopleVideos, "/api/v1/feeds/rss_feed_items/follow_users", "video")]
  [InlineData(NewsFeedScope.AllPodcasts, "/api/v1/rss-feed-items", "audio")]
  public async Task ChangingUnreadFilterStartsOverAndKeepsOtherFilters(NewsFeedScope scope, string path, string media)
  {
    var handler = new RecordingHandler([Page("old", "first"), Page("next", "second"), Page(null, "third"), Page(null, "fourth")]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var gate = new HackerNewsReferenceGate(_ => Task.FromResult(new HackerNewsConfigResponse(true, "1y")));
    await gate.RefreshAsync(Token);
    using var model = new NewsFeedsViewModel(new ApiNewsFeedService(new VouchaApiClient(http)),
        scope.GetKind(), scope, hackerNewsReferences: gate);
    model.UseViewer("reader");
    await model.ToggleHackerNewsFilterAsync(Token);
    await model.SetUnreadOnlyAsync(true, Token);
    await model.SetUnreadOnlyAsync(true, Token);
    await model.LoadMoreAsync(Token);
    Assert.Equal(["second", "third"], model.Items.Select(item => item.Id));
    await model.SetUnreadOnlyAsync(false, Token);
    Assert.Equal("fourth", Assert.Single(model.Items).Id);
    var query = $"{path}?limit=25&media_type={media}&has_hacker_news_references=true";
    Assert.Collection(handler.Requests,
        request => ApiQueryAssertions.Equal(query, request.PathAndQuery),
        request => ApiQueryAssertions.Equal(query + "&read=false", request.PathAndQuery),
        request => ApiQueryAssertions.Equal(query + "&read=false&after=next", request.PathAndQuery),
        request => ApiQueryAssertions.Equal(query, request.PathAndQuery));
  }

  [Fact]
  public async Task EmptyPagesStopAtBudgetUntilManualContinuation()
  {
    var cap = EmptyPageContinuation.MaxConsecutiveEmptyPages;
    var handler = new RecordingHandler(Enumerable.Range(1, cap).Select(i => Page($"cursor-{i}")).Append(Page(null, "found")));
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var model = new NewsFeedsViewModel(new ApiNewsFeedService(new VouchaApiClient(http)));
    model.UseViewer("reader");
    await model.SetUnreadOnlyAsync(true, Token);
    Assert.Empty(model.Items);
    Assert.True(model.HasMore);
    Assert.False(model.CanAutomaticallyLoadMore);
    Assert.Equal(cap, handler.Requests.Count);
    await model.LoadMoreAsync(Token);
    Assert.Equal("found", Assert.Single(model.Items).Id);
    Assert.False(model.HasMore);
    Assert.Equal(cap + 1, handler.Requests.Count);
    for (var i = 0; i <= cap; i++)
      ApiQueryAssertions.Equal("/api/v1/feeds/rss_feed_items/any?limit=25&media_type=article&read=false" +
          (i == 0 ? "" : $"&after=cursor-{i}"), handler.Requests[i].PathAndQuery);
  }

  [Fact]
  public async Task ViewerChangesDiscardTheFilterAndItsCursor()
  {
    var handler = new RecordingHandler([Page("private", "first"), Page(null, "second"), Page(null, "third")]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var model = new NewsFeedsViewModel(new ApiNewsFeedService(new VouchaApiClient(http)), NewsFeedScope.AllNews);
    model.UseViewer(null);
    await model.SetUnreadOnlyAsync(true, Token);
    Assert.Empty(handler.Requests);
    model.UseViewer("reader");
    await model.SetUnreadOnlyAsync(true, Token);
    Assert.True(model.HasMore);
    model.UseViewer("other");
    Assert.Empty(model.Items);
    Assert.False(model.HasMore);
    Assert.False(model.IsUnreadOnly);
    await model.LoadAsync(Token);
    await model.ReloadAfterSessionChangedAsync(false, Token);
    Assert.False(model.CanFilterUnread);
    const string query = "/api/v1/rss-feed-items?limit=25&media_type=article";
    Assert.Collection(handler.Requests,
        request => ApiQueryAssertions.Equal(query + "&read=false", request.PathAndQuery),
        request => ApiQueryAssertions.Equal(query, request.PathAndQuery),
        request => ApiQueryAssertions.Equal(query, request.PathAndQuery));
  }

  [Fact]
  public async Task NewViewerPreventsTheOldFilteredLoadFromSendingAfterConfigurationArrives()
  {
    var handler = new RecordingHandler([Page(null, "first"), Page(null, "second")]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var pending = new TaskCompletionSource<HackerNewsConfigResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
    var configuration = Task.FromResult(new HackerNewsConfigResponse(true, "1y"));
    var gate = new HackerNewsReferenceGate(_ => configuration);
    await gate.RefreshAsync(Token);
    using var model = new NewsFeedsViewModel(new ApiNewsFeedService(new VouchaApiClient(http)),
        NewsFeedKind.News, NewsFeedScope.AllNews, hackerNewsReferences: gate);
    model.UseViewer("reader");
    await model.ToggleHackerNewsFilterAsync(Token);

    configuration = pending.Task;
    var oldLoad = model.SetUnreadOnlyAsync(true, Token);
    Assert.True(model.IsLoading);
    model.UseViewer("other");
    configuration = Task.FromResult(new HackerNewsConfigResponse(true, "1y"));
    await model.LoadAsync(Token);
    pending.SetResult(new HackerNewsConfigResponse(true, "1y"));
    await oldLoad;

    Assert.Equal(2, handler.Requests.Count);
    Assert.DoesNotContain("read=", handler.PathAndQuery, StringComparison.Ordinal);
    Assert.Equal("second", Assert.Single(model.Items).Id);
    Assert.False(model.IsUnreadOnly);
  }

  private static RecordedResponse Page(string? cursor, string? id = null) => new(JsonSerializer.Serialize(new
  {
    results = id is null ? Array.Empty<object>() : new object[] { new { id, entity_id = id } },
    page_info = new { has_next_page = cursor is not null, end_cursor = cursor },
    rss_feed_items = id is null ? new Dictionary<string, object>() :
        new Dictionary<string, object> { [id] = new { id, title = id, published_at = "2026-01-01T00:00:00Z" } },
  }));
}
