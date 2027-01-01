using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.NewsFeeds;
using Xunit;

namespace Voucha.Client.Core.Tests.NewsFeeds;

public sealed partial class NewsFeedsViewModelTests
{
  private static NewsFeedItem Article => new("article", "Story", "Source", "Text",
      new Uri("https://publisher.example/article"), DateTimeOffset.UnixEpoch, DeliveryId: "delivery");

  [Fact]
  public async Task SuccessfulOpenMarksTheArticleOnceAndPreservesManualUnreadUntilReopened()
  {
    var session = new ReaderSession();
    var service = new RecordingNewsFeedService([Article, Article with { DeliveryId = "shared" }]);
    using var model = new NewsFeedsViewModel(service, NewsFeedScope.AllNews);
    model.UseViewer("viewer");
    await model.LoadAsync(TestContext.Current.CancellationToken);
    Assert.Equal(2, model.Items.Count);
    Assert.Empty(service.ReadMutations);
    await model.OpenSourceAsync(model.Items[0], session, () => Task.FromResult(false));
    Assert.Empty(service.ReadMutations);
    await model.OpenSourceAsync(model.Items[1], session, () => Task.FromResult(true));
    Assert.All(model.Items, row => Assert.True(row.IsRead));
    await model.OpenSourceAsync(model.Items[0], session, () => Task.FromResult(true));
    Assert.Equal([("article", true)], service.ReadMutations);
    await model.ToggleReadAsync(model.Items[1], TestContext.Current.CancellationToken);
    Assert.All(model.Items, row => Assert.False(row.IsRead));
    Assert.Equal(["delivery", "shared"], model.Items.Select(row => row.FeedRowId));
    await model.OpenSourceAsync(model.Items[0], session, () => Task.FromResult(true));
    Assert.Equal([("article", true), ("article", false), ("article", true)], service.ReadMutations);
  }

  [Fact]
  public async Task CompactOpenCannotTransferAWriteAcrossAViewerOrReload()
  {
    var session = new ReaderSession();
    var service = new RecordingNewsFeedService([Article]);
    using var model = new NewsFeedsViewModel(service, NewsFeedScope.AllNews);
    model.UseViewer("viewer");
    await model.LoadAsync(TestContext.Current.CancellationToken);
    var held = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
    var opening = model.OpenSourceAsync(model.Items[0], session, () => held.Task);
    session.Current = new(new User("other", "other"));
    held.SetResult(true);
    await opening;
    Assert.Empty(service.ReadMutations);
    session.Current = new(new User("viewer", "viewer"));
    await model.OpenSourceAsync(model.Items[0], session, async () =>
    {
      await model.LoadAsync(TestContext.Current.CancellationToken);
      return true;
    });
    Assert.Empty(service.ReadMutations);
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task AnonymousAndSuspendedOpensDoNotChangeBookmarks(bool suspended)
  {
    var session = new ReaderSession
    {
      Current = suspended ? new(new User("viewer", "viewer", SuspendedAt: DateTimeOffset.UnixEpoch)) : SessionSnapshot.Anonymous,
    };
    var service = new RecordingNewsFeedService([Article]);
    using var model = new NewsFeedsViewModel(service, NewsFeedScope.AllNews);
    await model.LoadAsync(TestContext.Current.CancellationToken);
    Assert.False(model.CanChangeRead(session.Current));
    await model.OpenSourceAsync(model.Items[0], session, () => Task.FromResult(true));
    Assert.Empty(service.ReadMutations);
    var focused = new FocusedReader();
    using var detail = new RssFeedItemDetailViewModel(focused, Article.Id, NewsFeedItemKind.Article, sessionStore: session);
    await detail.LoadAsync(TestContext.Current.CancellationToken);
    Assert.True(detail.HasDetail);
    Assert.False(detail.CanChangeRead);
    await detail.ChangeReadAsync(TestContext.Current.CancellationToken);
    Assert.Empty(focused.Writes);
  }

  [Fact]
  public async Task DetailMarksOnlyTheFirstSuccessfulOpenAndKeepsTheButtonAfterClearing()
  {
    var session = new ReaderSession();
    var service = new FocusedReader { FailFetch = true };
    using var detail = new RssFeedItemDetailViewModel(service, Article.Id, NewsFeedItemKind.Article, sessionStore: session);
    var token = TestContext.Current.CancellationToken;
    await detail.LoadAsync(token);
    Assert.Empty(service.Writes);
    service.FailFetch = false;
    await detail.LoadAsync(token);
    Assert.True(detail.ReadActionEnabled);
    Assert.Equal("Mark unread", detail.ReadActionLabel);
    await detail.ChangeReadAsync(token);
    Assert.Equal("Mark read", detail.ReadActionLabel);
    await detail.LoadAsync(token);
    Assert.Equal([("article", true), ("article", false)], service.Writes);
    session.Current = SessionSnapshot.Anonymous;
    Assert.False(detail.CanChangeRead);
    await detail.ChangeReadAsync(token);
    Assert.Equal(2, service.Writes.Count);
  }

  [Fact]
  public async Task FailedWriteKeepsTheLoadedArticleAndDoesNotRevealTransportErrors()
  {
    var service = new FocusedReader { Write = Task.FromException(new HttpRequestException("private")) };
    using var detail = new RssFeedItemDetailViewModel(service, Article.Id, NewsFeedItemKind.Article, sessionStore: new ReaderSession());
    await detail.LoadAsync(TestContext.Current.CancellationToken);
    Assert.Equal("Action failed", detail.ErrorMessage);
    Assert.False(detail.Detail?.Item.IsRead);
    service.Write = Task.FromException(new UnauthorizedAccessException("private"));
    await detail.ChangeReadAsync(TestContext.Current.CancellationToken);
    Assert.Equal("Action failed", detail.ErrorMessage);
    service.Write = Task.CompletedTask;
    await detail.ChangeReadAsync(TestContext.Current.CancellationToken);
    Assert.True(detail.Detail?.Item.IsRead);
    Assert.Null(detail.ErrorMessage);
  }

  [Fact]
  public async Task PendingReadIsExclusiveAndItsCompletionCannotChangeANewViewer()
  {
    var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var session = new ReaderSession();
    var service = new FocusedReader { Write = held.Task };
    using var detail = new RssFeedItemDetailViewModel(service, Article.Id, NewsFeedItemKind.Article, sessionStore: session);
    var loading = detail.LoadAsync(TestContext.Current.CancellationToken);
    Assert.False(detail.ReadActionEnabled);
    await detail.ChangeReadAsync(TestContext.Current.CancellationToken);
    Assert.Single(service.Writes);
    session.Current = new(new User("other", "other"));
    held.SetResult();
    await loading;
    Assert.False(detail.Detail?.Item.IsRead);
    Assert.False(detail.CanChangeRead);
  }

  [Fact]
  public async Task ActiveRelatedSourceUsesItsOwnIdAndDoesNotMarkTheLead()
  {
    var group = new StoryRelatedArticles("story", "lead", [Article], new PageInfo(null, false, null),
        Voucha.Client.Core.Localization.UiLocalization.English);
    var service = new RecordingNewsFeedService([Article with { Id = "lead", DeliveryId = null, StoryArticles = group }]);
    using var model = new NewsFeedsViewModel(service, NewsFeedScope.AllNews);
    await model.LoadAsync(TestContext.Current.CancellationToken);
    await model.OpenSourceAsync(group.Items[0], new ReaderSession(), () => Task.FromResult(true));
    Assert.Equal([("article", true)], service.ReadMutations);
    Assert.True(group.Items[0].IsRead);
    Assert.False(model.Items[0].IsRead);
  }

  [Fact]
  public async Task DisappearingDetailDiscardsLateWriteAndDoesNotMarkAgainWhenReattached()
  {
    var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var service = new FocusedReader { Write = held.Task };
    using var detail = new RssFeedItemDetailViewModel(service, Article.Id, NewsFeedItemKind.Article, sessionStore: new ReaderSession());
    var loading = detail.LoadAsync(TestContext.Current.CancellationToken);
    detail.Deactivate();
    held.SetResult();
    await loading;
    Assert.False(detail.HasDetail);
    await detail.LoadAsync(TestContext.Current.CancellationToken);
    Assert.True(detail.HasDetail);
    Assert.Single(service.Writes);
  }

  [Fact]
  public async Task SourceOpenAndManualUndoPinTheNativeSessionAtDispatch()
  {
    using var handler = new ReadRequests();
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var session = new ReaderSession { Current = new(new User("viewer", "viewer")) { NativeSessionEpoch = 42 } };
    var service = new ApiNewsFeedService(new VouchaApiClient(http));
    using var model = new NewsFeedsViewModel(service, NewsFeedScope.AllNews);
    var token = TestContext.Current.CancellationToken;
    await model.LoadAsync(token);
    await model.OpenSourceAsync(Assert.Single(model.Items), session, () => Task.FromResult(true));
    await model.ToggleReadForViewerAsync(Assert.Single(model.Items), session.Current, token);
    Assert.Equal([(HttpMethod.Put, 42L), (HttpMethod.Delete, 42L)], handler.Writes);
  }

  private sealed class ReadRequests : HttpMessageHandler
  {
    public List<(HttpMethod Method, long Epoch)> Writes { get; } = [];
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      if (request.Method == HttpMethod.Get)
        return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
        {
          Content = new StringContent("""{"results":[{"id":"a"}],"page_info":{"has_next_page":false},"rss_feed_items":{"a":{"id":"a","data":{"title":"Item"}}}}"""),
        });
      request.Options.TryGetValue(ClientMetadataHandler.ExpectedSessionEpoch, out var epoch);
      Writes.Add((request.Method, epoch));
      return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.NoContent));
    }
  }

  private sealed class FocusedReader : IRssFeedItemDetailService, INewsReadService
  {
    public List<(string Id, bool Read)> Writes { get; } = [];
    public Task Write { get; set; } = Task.CompletedTask;
    public bool FailFetch { get; set; }
    public Task<RssFeedItemDetail> FetchAsync(string itemId, NewsFeedItemKind kind, CancellationToken cancellationToken = default) =>
        FailFetch ? Task.FromException<RssFeedItemDetail>(new HttpRequestException()) : Task.FromResult(new RssFeedItemDetail(Article, null));
    public Task SetReadAsync(string itemId, bool read, CancellationToken cancellationToken = default)
    {
      Writes.Add((itemId, read));
      return Write;
    }
  }

  private sealed class ReaderSession : ISessionStore
  {
    public SessionSnapshot Current { get; set; } = new(new User("viewer", "viewer"));
    public event EventHandler<SessionChangedEventArgs>? SessionChanged { add { } remove { } }
    public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task SignOutAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
  }
}
