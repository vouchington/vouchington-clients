using System.Net;
using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.NewsFeeds;
using Xunit;

namespace Voucha.Client.Core.Tests.NewsFeeds;

public sealed partial class NewsFeedsViewModelTests
{
  [Fact]
  public async Task InlineReadUsesConfirmedIdsAndKeepsDeliveredRowsStableThroughUndo()
  {
    using var handler = new ReadBatchHandler();
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var session = new ReaderSession { Current = new(new User("viewer", "viewer")) { NativeSessionEpoch = 4 } };
    using var model = new NewsFeedsViewModel(new ApiNewsFeedService(new(http)), NewsFeedScope.AllNews);
    model.UseViewer("viewer");
    model.BeginReading(session);
    await model.LoadAsync(TestContext.Current.CancellationToken);
    var article = model.Items[0];
    Assert.False(model.InlineReading);
    Assert.Equal("Brief", article.ReadingSummary);
    Assert.Equal("<p>Full article</p>", article.InlineHtml);
    Assert.True((article with { Summary = "" }).HasReadingContent);
    Assert.False((article with { Summary = "", InlineHtml = "<script>bad()</script>" }).HasReadingContent);
    Assert.False(model.QueueInlineRead(article));
    model.InlineReading = true;
    Assert.True(model.QueueInlineRead(article));
    Assert.False(model.QueueInlineRead(model.Items[1]));
    Assert.True(model.QueueInlineRead(model.Items[2]));
    Assert.True(model.QueueInlineRead(model.Items[3]));
    Assert.Empty(handler.Chunks);
    await model.FlushInlineReadsAsync();
    Assert.Equal(["a,b", "a", "b", "c"], handler.Chunks);
    Assert.True(article.IsRead);
    Assert.True(model.Items[1].IsRead);
    Assert.False(model.Items[2].IsRead);
    Assert.True(model.Items[3].IsRead);
    Assert.Equal(["b"], model.Items.Where(row => row.ReadStatus.SaveFailed).Select(row => row.Id));
    Assert.Same(article, model.Items[0]);
    Assert.Equal("Mark unread", article.ReadStatus.Label);
    handler.RejectUndo = true;
    await model.ToggleReadForViewerAsync(article, session.Current, TestContext.Current.CancellationToken);
    Assert.NotNull(model.ErrorMessage);
    Assert.True(article.IsRead);
    handler.RejectUndo = false;
    await model.ToggleReadForViewerAsync(article, session.Current, TestContext.Current.CancellationToken);
    Assert.Equal(1, handler.Undo);
    Assert.Null(model.ErrorMessage);
    Assert.Same(article, model.Items[0]);
    Assert.False(model.Items[1].IsRead);
    Assert.Equal("Mark read", article.ReadStatus.Label);
    Assert.False(model.QueueInlineRead(article));
    await model.LoadAsync(TestContext.Current.CancellationToken);
    Assert.False(model.QueueInlineRead(model.Items[0]));
    Assert.Empty(model.PendingReadIds);
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task ExitFlushDoesNotWaitForEarlierBatchOrTransferItToANewSession(bool changeViewer)
  {
    using var handler = new ReadBatchHandler { Hold = true };
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var session = new ReaderSession { Current = new(new User("viewer", "viewer")) { NativeSessionEpoch = 4 } };
    using var model = new NewsFeedsViewModel(new ApiNewsFeedService(new(http)), NewsFeedScope.AllNews) { InlineReading = true };
    model.UseViewer("viewer");
    model.BeginReading(session);
    await model.LoadAsync(TestContext.Current.CancellationToken);
    Assert.True(model.QueueInlineRead(model.Items[0]));
    var saving = model.FlushInlineReadsAsync();
    await handler.Started.Task.WaitAsync(TestContext.Current.CancellationToken);
    Assert.True(model.QueueInlineRead(model.Items[3]));
    if (changeViewer) session.Current = session.Current with { NativeSessionEpoch = 5 };
    await model.FlushInlineReadsAsync();
    Assert.Equal(changeViewer ? ["a"] : new[] { "a", "c" }, handler.Chunks);
    handler.Release.SetResult();
    await saving;
    Assert.Equal(!changeViewer, model.Items[0].IsRead);
    Assert.Equal(!changeViewer, model.Items[3].IsRead);
    Assert.Empty(model.PendingReadIds);
    session.Current = new(new User("viewer", "viewer", SuspendedAt: DateTimeOffset.UnixEpoch));
    model.BeginReading(session);
    Assert.False(model.QueueInlineRead(model.Items[2]));
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task OldReadCannotBlockOrSettleTheNewSessionsAction(bool automatic)
  {
    using var handler = new ReadBatchHandler { Hold = true };
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var session = new ReaderSession { Current = new(new User("viewer", "viewer")) { NativeSessionEpoch = 4 } };
    using var model = new NewsFeedsViewModel(new ApiNewsFeedService(new(http)), NewsFeedScope.AllNews) { InlineReading = true };
    var token = TestContext.Current.CancellationToken;
    model.UseViewer("viewer");
    model.BeginReading(session);
    await model.LoadAsync(token);
    var old = model.Items[0];
    if (automatic) Assert.True(model.QueueInlineRead(old));
    var saving = automatic ? model.FlushInlineReadsAsync() : model.ToggleReadForViewerAsync(old, session.Current, token);
    await handler.Started.Task.WaitAsync(token);
    Assert.Contains(old.Id, model.PendingReadIds);
    session.Current = session.Current with { NativeSessionEpoch = 5 };
    model.BeginReading(session);
    Assert.Empty(model.PendingReadIds);
    await model.LoadAsync(token);
    Assert.False(model.QueueInlineRead(old));
    Assert.True(model.QueueInlineRead(model.Items[0]));
    handler.Release.SetResult();
    await saving;
    Assert.False(model.Items[0].IsRead);
    Assert.Contains(old.Id, model.PendingReadIds);
    model.BeginReading(new ReaderSession());
    Assert.Empty(model.PendingReadIds);
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task RefreshDropsEarlierReadsButKeepsOverlappingWrites(bool pageFirst)
  {
    using var handler = new ReadBatchHandler { Hold = true };
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var session = new ReaderSession { Current = new(new User("viewer", "viewer")) { NativeSessionEpoch = 4 } };
    using var model = new NewsFeedsViewModel(new ApiNewsFeedService(new(http)), NewsFeedScope.AllNews) { InlineReading = true };
    var token = TestContext.Current.CancellationToken;
    model.UseViewer("viewer");
    model.BeginReading(session);
    await model.LoadAsync(token);
    Assert.True(model.QueueInlineRead(model.Items[0]));
    var write = model.FlushInlineReadsAsync();
    await handler.Started.Task.WaitAsync(token);
    handler.HoldPage = true;
    var refresh = model.LoadAsync(token);
    await handler.RefreshStarted.Task.WaitAsync(token);
    if (pageFirst)
    {
      handler.ReleasePage.SetResult();
      await refresh;
    }
    handler.Release.SetResult();
    await write;
    handler.ReleasePage.TrySetResult();
    await refresh;
    Assert.True(model.Items[0].IsRead);
    Assert.True(model.Items[1].IsRead);

    await model.LoadAsync(token);
    Assert.False(model.Items[0].IsRead);
    Assert.False(model.Items[1].IsRead);
    Assert.True(model.QueueInlineRead(model.Items[0]));
  }

  private sealed class ReadBatchHandler : HttpMessageHandler
  {
    public List<string> Chunks { get; } = [];
    public bool HoldUndo { get; init; }
    public Func<HttpResponseMessage>? Refusal { get; set; }
    public bool RejectBatch { get; set; }
    public bool RejectUndo { get; set; }
    public int Undo { get; private set; }
    public bool Hold { get; init; }
    public TaskCompletionSource RefreshStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource ReleasePage { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public bool HoldPage { get; set; }
    public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      if (request.Method == HttpMethod.Get && HoldPage)
      {
        RefreshStarted.TrySetResult();
        await ReleasePage.Task.WaitAsync(cancellationToken);
      }
      if (request.Method == HttpMethod.Get) return new(HttpStatusCode.OK)
      {
        Content = new StringContent("""
            {"results":[{"id":"a"},{"id":"share","entity_id":"a","delivery_type":"share"},{"id":"b"},{"id":"c"}],
             "page_info":{"has_next_page":false},"bookmark_batch_limit":2,
             "rss_feed_items":{"a":{"id":"a","data":{"description":"Brief"}},"b":{"id":"b"},"c":{"id":"c"}},
             "rss_feed_item_content_html":{"a":"<p>Full article</p>","b":"B","c":"C"}}
            """)
      };
      Assert.True(request.Options.TryGetValue(ClientMetadataHandler.ExpectedSessionEpoch, out var epoch));
      Assert.Equal(4, epoch);
      if (request.Method == HttpMethod.Delete)
      {
        Assert.Equal("/api/v1/bookmarks/rss_feed_item/a/read", request.RequestUri?.AbsolutePath);
        if (HoldUndo)
        {
          Started.SetResult();
          await Release.Task.WaitAsync(cancellationToken);
        }
        if (Refusal is not null) return Refusal();
        if (RejectUndo) return new(HttpStatusCode.BadRequest);
        Undo++;
        return new(HttpStatusCode.NoContent);
      }
      if (request.RequestUri?.AbsolutePath == "/api/v1/bookmarks/rss_feed_item/a/read")
      {
        Assert.Equal(HttpMethod.Put, request.Method);
        Started.SetResult();
        await Release.Task.WaitAsync(cancellationToken);
        return new(HttpStatusCode.NoContent);
      }
      Assert.Equal("viewer", Assert.Single(request.Headers.GetValues("X-Expected-Viewer-Id")));
      Assert.Equal(HttpMethod.Put, request.Method);
      Assert.Equal("/api/v1/bookmarks/batch", request.RequestUri?.AbsolutePath);
      using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
      Assert.Equal("rss_feed_item", body.RootElement.GetProperty("entity_type").GetString());
      Assert.Equal("read", body.RootElement.GetProperty("predicate").GetString());
      var ids = body.RootElement.GetProperty("entity_ids").Deserialize<string[]>()!;
      if (RejectBatch) return new(HttpStatusCode.ServiceUnavailable);
      Chunks.Add(string.Join(',', ids));
      if (ids.Length > 1)
      {
        var rejected = new HttpResponseMessage(HttpStatusCode.UnprocessableEntity);
        rejected.Headers.Add("X-Bookmark-Batch-Limit", "1");
        return rejected;
      }
      if (Hold && ids[0] == "a")
      {
        Started.SetResult();
        await Release.Task.WaitAsync(cancellationToken);
      }
      return new(HttpStatusCode.OK)
      {
        Content = new StringContent(JsonSerializer.Serialize(new { entity_ids = ids[0] == "b" ? new[] { "unexpected" } : ids }))
      };
    }
  }
}
