using System.Net;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Lists;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Tests.Api;
using Voucha.Client.Core.Tests.Support;
using Xunit;

namespace Voucha.Client.Core.Tests.Lists;

public sealed partial class ListsViewModelTests
{
  private static string SavedFeed => ApiFixtureLoader.LoadResponse("native.followed-list-feed.default");

  [Fact]
  public async Task FeedOffersStaffConfirmationAndKeepsTheOriginalReadRetryTime()
  {
    using var handler = new RecordingHandler([
      new("{}"),
      new("""{"code":"STAFF_MFA_REQUIRED"}""", HttpStatusCode.Forbidden),
      new(SavedFeed),
      new("""{"retry_after_seconds":120}""", HttpStatusCode.TooManyRequests),
    ]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var model = new ListsViewModel(new VouchaApiClient(http));
    var session = new ListSession();
    var clock = new ConfirmationClock();
    var feed = model.CreateFollows(session, session.Current)!.OpenFeed(clock)!;
    await feed.LoadAsync();
    Assert.Equal(UiMessageKey.SharedStaffMfaBannerBody, feed.LoadError?.Key);
    await feed.LoadAsync();
    Assert.Null(feed.LoadError);
    var row = Assert.Single(feed.Rows);
    await feed.MarkUnreadAsync(row);
    var expected = clock.GetUtcNow().AddSeconds(120).LocalDateTime;
    clock.Advance(TimeSpan.FromSeconds(30));
    var error = Assert.IsType<UiText>(feed.Error(row));
    Assert.NotNull(error.Parts);
    Assert.Equal(UiMessageKey.SharedRateLimitRetryLater, error.Parts[0].Key);
    Assert.Equal(UiMessageKey.SharedContributionRetryAt, error.Parts[1].Key);
    var wait = Assert.Single(error.Parts[1].Arguments);
    Assert.Equal("wait", wait.Name);
    Assert.Equal(expected, Assert.IsType<DateTime>(wait.Value));
    Assert.True(feed.IsRead(row));
  }

  [Theory]
  [InlineData("review", "review")]
  [InlineData("blog_post", "blog-post")]
  public async Task FeedKeepsNestedCommentLinksWithoutBookmarksAndRejectsWrongRoots(string rootType, string segment)
  {
    const string page = """
        {"results":[{"id":"a"},{"id":"b"},{"id":"c"}],"list_items":{
          "a":{"id":"a","item_type":"post","entity_id":"p","list_id":"one","list_name":"First","is_read":true},
          "b":{"id":"b","item_type":"post","entity_id":"no-root","list_id":"one","list_name":"First"},
          "c":{"id":"c","item_type":"post","entity_id":"bad-root","list_id":"one","list_name":"First"}},
        "posts":{"p":{"id":"p","post_type":"comment","root_post_id":"r","root_post_type":"root-kind","markdown":"Text"},
          "no-root":{"id":"no-root","post_type":"comment","root_post_id":"r"},
          "bad-root":{"id":"bad-root","post_type":"comment","root_post_type":"review","root_post_id":"../r"}},
        "rss_feed_items":{},"page_info":{"has_next_page":false}}
        """;
    using var handler = new RecordingHandler([new("{}"), new(page.Replace("root-kind", rootType, StringComparison.Ordinal))]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var model = new ListsViewModel(new VouchaApiClient(http));
    var session = new ListSession();
    var feed = model.CreateFollows(session, session.Current)!.OpenFeed()!;
    await feed.LoadAsync();
    Assert.Null(feed.LoadError);
    var row = Assert.Single(feed.Rows);
    Assert.True(feed.IsRead(row));
    Assert.Equal($"voucha://{segment}/r/comment/p", row.Target.AbsoluteUri);
    Assert.Equal("Text", row.Summary);
  }

  [Fact]
  public async Task FeedBoundsEmptyContinuationRetriesAndHonorsBookmarkOverEntry()
  {
    using var handler = new RecordingHandler(Enumerable.Range(1, 2)
        .Select(i => new RecordedResponse(Empty.Replace("opaque/+", "p/" + i, StringComparison.Ordinal)
            .Replace("\"lists\":{}", "\"list_items\":{},\"posts\":{},\"rss_feed_items\":{},\"bookmarks\":{}", StringComparison.Ordinal)))
        .Prepend(new("""{"reader":{"empty_page_limit":2,"compact_page_size":19,"inline_page_size":8}}"""))
        .Append(new("", HttpStatusCode.ServiceUnavailable))
        .Append(new(SavedFeed.Replace("\"read\": true", "\"read\": false", StringComparison.Ordinal))));
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var model = new ListsViewModel(new VouchaApiClient(http));
    var session = new ListSession();
    var feed = model.CreateFollows(session, session.Current)!.OpenFeed()!;
    await feed.LoadAsync();
    Assert.Equal(3, handler.Requests.Count);
    Assert.Equal("/api/v1/content-limits", handler.Requests[0].PathAndQuery);
    Assert.Equal("/api/v1/lists/feed?limit=19", handler.Requests[1].PathAndQuery);
    Assert.Empty(feed.Rows);
    Assert.True(feed.HasMore);
    await feed.LoadAsync(inline: true);
    Assert.NotNull(feed.LoadError);
    await feed.LoadAsync(inline: true);
    Assert.Null(feed.LoadError);
    Assert.False(feed.HasMore);
    Assert.Equal("/api/v1/lists/feed?after=p%2F2&limit=8", handler.Requests[^1].PathAndQuery);
    Assert.Equal(handler.Requests[^2].PathAndQuery, handler.Requests[^1].PathAndQuery);
    var row = Assert.Single(feed.Rows);
    Assert.False(feed.IsRead(row));
    Assert.Equal("voucha://news/?rss_item=item-1", row.Target.AbsoluteUri);
    await feed.MarkUnreadAsync(row);
    Assert.Equal(5, handler.Requests.Count);
  }

  [Fact]
  public async Task FeedPreservesEntryOrderAttributionAndUnreadAcrossRepeatedTargets()
  {
    const string page = """
        {"results":[{"id":"b"},{"id":"a"},{"id":"b"},{"id":"unsafe"}],
        "list_items":{
          "a":{"id":"a","item_type":"post","entity_id":"p","list_id":"one","list_name":"First","is_read":true},
          "b":{"id":"b","item_type":"post","entity_id":"p","list_id":"two","list_name":"Second","is_read":true},
          "unsafe":{"id":"unsafe","item_type":"post","entity_id":"p?","list_id":"one","list_name":"First"}},
        "posts":{"p":{"id":"p","title":"Hydrated","post_type":"review"}},"rss_feed_items":{},"bookmarks":{},
        "posts_metrics":{"p":{"count":{"descendants":17,"children":3},
          "count_capped":{"children":true,"descendants":false},"bookmarks_capped":{"follow":false,"save":false}}},
        "post_elections":{"p":{"id":"p","votes_count_up":12,"votes_count_down":4,"votes_score_net":8}},
        "election_votes":{"p":{"entity_id":"p","user_id":"reader","choice":"like"}},
        "page_info":{"has_next_page":false}}
        """;
    using var handler = new RecordingHandler([new("{}"), new(page), new("", HttpStatusCode.TooManyRequests), new("", HttpStatusCode.NoContent)]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var model = new ListsViewModel(new VouchaApiClient(http));
    var session = new ListSession();
    var feed = model.CreateFollows(session, session.Current)!.OpenFeed()!;
    await feed.LoadAsync();
    Assert.Equal(["two", "one"], feed.Rows.Select(row => row.ListId));
    Assert.All(feed.Rows, row => Assert.Equal("Hydrated", UiLocalization.English.Resolve(row.Title)));
    Assert.All(feed.Rows, row =>
    {
      Assert.Equal(17, row.Comments);
      Assert.False(row.CommentsCapped);
      Assert.Equal(12, row.Post?.VoteCountUp);
      Assert.Equal(4, row.Post?.VoteCountDown);
      Assert.Equal(ElectionVoteChoice.Like, row.Post?.CurrentVoteChoice);
    });
    await feed.MarkUnreadAsync(feed.Rows[0]);
    Assert.Equal(UiMessageKey.SharedRateLimitRetryLater, feed.Error(feed.Rows[1])?.Key);
    await feed.MarkUnreadAsync(feed.Rows[1]);
    Assert.Equal(HttpMethod.Delete, handler.Method);
    Assert.Equal("/api/v1/bookmarks/post/p/read", handler.PathAndQuery);
    Assert.All(feed.Rows, row => Assert.False(feed.IsRead(row)));
    Assert.Null(feed.Error(feed.Rows[0]));
    session.Current = SessionSnapshot.Anonymous;
    Assert.Empty(feed.Rows);
  }

  [Fact]
  public async Task HiddenMismatchedOrMissingTargetsAreNotDisplayedOnLaterPages()
  {
    const string page = """
        {"results":[{"id":"wrong"},{"id":"hidden"},{"id":"absent"},{"id":"visible"}],
        "list_items":{
          "wrong":{"id":"wrong","item_type":"post","entity_id":"mismatch","list_id":"one","list_name":"First"},
          "hidden":{"id":"hidden","item_type":"post","entity_id":"q","list_id":"one","list_name":"First"},
          "absent":{"id":"absent","item_type":"rss_feed_item","entity_id":"r","list_id":"one","list_name":"First"},
          "visible":{"id":"visible","item_type":"post","entity_id":"p","list_id":"one","list_name":"First"}},
        "posts":{"p":{"id":"p","post_type":"review","title":"New"},"q":{"id":"q","post_type":"review","title":"Hidden"},
          "mismatch":{"id":"q","post_type":"review","title":"Wrong"}},"rss_feed_items":{},
        "bookmarks":{"q":{"hide":true}},"page_info":{"has_next_page":false}}
        """;
    using var handler = new RecordingHandler([
        new("{}"), new(SavedFeed.Replace("\"end_cursor\": null", "\"end_cursor\": \"more\"", StringComparison.Ordinal)
            .Replace("\"has_next_page\": false", "\"has_next_page\": true", StringComparison.Ordinal)), new(page)]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var model = new ListsViewModel(new VouchaApiClient(http));
    var session = new ListSession();
    var feed = model.CreateFollows(session, session.Current)!.OpenFeed()!;
    await feed.LoadAsync();
    Assert.Single(feed.Rows);
    await feed.LoadAsync();
    Assert.Equal(["list-item-1", "visible"], feed.Rows.Select(row => row.Id));
    Assert.False(feed.HasMore);
  }

  [Fact]
  public async Task UnfollowingInvalidatesInFlightFeedAndItsUnreadActions()
  {
    using var handler = new FeedHandler();
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var model = new ListsViewModel(new VouchaApiClient(http));
    var session = new ListSession();
    var library = model.CreateFollows(session, session.Current)!;
    await library.LoadAsync();
    var feed = library.OpenFeed()!;
    await feed.LoadAsync();
    var row = Assert.Single(feed.Rows);
    var marking = feed.MarkUnreadAsync(row);
    Assert.True(feed.Pending(row));
    await feed.MarkUnreadAsync(row);
    await library.ChangeAsync("list-2", false);
    handler.Finish.SetResult(new HttpResponseMessage(HttpStatusCode.NoContent));
    await marking;
    Assert.Empty(feed.Rows);
    Assert.NotSame(feed, library.OpenFeed());
    Assert.Single(handler.Deletes);
  }

  private sealed class FeedHandler : HttpMessageHandler
  {
    public TaskCompletionSource<HttpResponseMessage> Finish { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public List<string> Deletes { get; } = [];
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      if (request.RequestUri!.AbsolutePath == "/api/v1/content-limits")
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}") });
      Assert.Equal("reader", Assert.Single(request.Headers.GetValues("X-Expected-Viewer-Id")));
      var path = request.RequestUri!.AbsolutePath;
      if (request.Method == HttpMethod.Get)
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        { Content = new StringContent(path == "/api/v1/lists/feed" ? SavedFeed : Following) });
      if (path == "/api/v1/bookmarks/list/list-2/follow") return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NoContent));
      Assert.Equal("/api/v1/bookmarks/rss_feed_item/item-1/read", path);
      Deletes.Add(path);
      return Finish.Task;
    }
  }
}
