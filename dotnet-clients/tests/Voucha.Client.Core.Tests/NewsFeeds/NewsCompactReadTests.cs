using System.Net;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.NewsFeeds;
using Xunit;

namespace Voucha.Client.Core.Tests.NewsFeeds;

public sealed partial class NewsFeedsViewModelTests
{
  [Theory]
  [InlineData(false, false)]
  [InlineData(false, true)]
  [InlineData(true, false)]
  [InlineData(true, true)]
  public async Task CompactReadKeepsOptimisticFeedbackAcrossOtherReceiptsAndPages(bool append, bool refuse)
  {
    using var handler = new CompactReadHandler(refuse);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var session = new ReaderSession { Current = new(new User("viewer", "viewer")) { NativeSessionEpoch = 4 } };
    using var model = new NewsFeedsViewModel(new ApiNewsFeedService(new(http)), NewsFeedScope.AllNews);
    var token = TestContext.Current.CancellationToken;
    model.UseViewer("viewer");
    model.BeginReading(session);
    await model.LoadAsync(token);
    await model.ToggleReadForViewerAsync(model.Items[0], session.Current, token);
    Assert.True(model.Items[0].IsRead);
    var undo = model.ToggleReadForViewerAsync(model.Items[0], session.Current, token);
    try
    {
      await handler.Started.Task.WaitAsync(token);
      Assert.False(model.Items[0].IsRead);
      if (append) await model.LoadMoreAsync(token);
      else await model.ToggleReadForViewerAsync(model.Items[2], session.Current, token);
      var copies = model.Items.Where(item => item.Id == "a").ToList();
      Assert.Equal(append ? 3 : 2, copies.Count);
      Assert.All(copies, item => Assert.False(item.IsRead));
      Assert.Contains("a", model.PendingReadIds);
      model.OnUiLocaleChanged();
      Assert.All(model.Items.Where(item => item.Id == "a"), item => Assert.False(item.IsRead));
    }
    finally
    {
      handler.Release.TrySetResult();
      await undo;
    }

    Assert.Empty(model.PendingReadIds);
    Assert.Equal(refuse, model.HasError);
    Assert.All(model.Items.Where(item => item.Id == "a"), item => Assert.Equal(refuse, item.IsRead));
    Assert.Equal(!append, model.Items[2].IsRead);
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task CompactReadRestoresDistinctBaselinesOnRefusalOrReaderReplacement(bool replaceReader)
  {
    using var handler = new CompactReadHandler(refuse: !replaceReader);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var session = new ReaderSession { Current = new(new User("viewer", "viewer")) { NativeSessionEpoch = 4 } };
    using var model = new NewsFeedsViewModel(new ApiNewsFeedService(new(http)), NewsFeedScope.AllNews);
    var token = TestContext.Current.CancellationToken;
    model.UseViewer("viewer");
    model.BeginReading(session);
    await model.LoadAsync(token);
    model.Items[0].ReadStatus.Confirm(true);
    var undo = model.ToggleReadForViewerAsync(model.Items[0], session.Current, token);
    try
    {
      await handler.Started.Task.WaitAsync(token);
      model.OnUiLocaleChanged();
      Assert.False(model.Items[0].IsRead);
      Assert.False(model.Items[1].IsRead);
      if (replaceReader)
      {
        session.Current = session.Current with { NativeSessionEpoch = 5 };
        model.BeginReading(session);
        Assert.True(model.Items[0].IsRead);
        Assert.Empty(model.PendingReadIds);
      }
    }
    finally
    {
      handler.Release.TrySetResult();
      await undo;
    }
    Assert.True(model.Items[0].IsRead);
    Assert.False(model.Items[1].IsRead);
    Assert.Equal(!replaceReader, model.HasError);
  }

  private sealed class CompactReadHandler(bool refuse) : HttpMessageHandler
  {
    private int pages;

    public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      if (request.Method == HttpMethod.Get)
      {
        return new(HttpStatusCode.OK)
        {
          Content = new StringContent(++pages == 1
              ? """
                {"results":[{"id":"a"},{"id":"copy","entity_id":"a","delivery_type":"share"},{"id":"b"}],
                 "page_info":{"has_next_page":true,"end_cursor":"next"},"rss_feed_items":{"a":{"id":"a"},"b":{"id":"b"}}}
                """
              : """
                {"results":[{"id":"more","entity_id":"a","delivery_type":"share"}],
                 "page_info":{"has_next_page":false},"rss_feed_items":{"a":{"id":"a"}}}
                """),
        };
      }
      if (request.Method == HttpMethod.Put) return new(HttpStatusCode.NoContent);
      Assert.Equal(HttpMethod.Delete, request.Method);
      Assert.Equal("/api/v1/bookmarks/rss_feed_item/a/read", request.RequestUri?.AbsolutePath);
      Started.SetResult();
      await Release.Task.WaitAsync(cancellationToken);
      return new(refuse ? HttpStatusCode.BadRequest : HttpStatusCode.NoContent);
    }
  }
}
