using System.Net;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Lists;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.Core.Tests.Lists;

public sealed partial class ListsViewModelTests
{
  private const string Following = """
      {"results":[{"id":"list-2"},{"id":"list-2"},{"id":"old"}],
       "lists":{"list-2":{"id":"list-2","name":"Travel","visibility":"public","owner_user_id":"owner"}},
       "unavailable_list_ids":["gone"],"page_info":{"has_next_page":false}}
      """;
  private const string Empty = """
      {"results":[],"lists":{},"unavailable_list_ids":[],"page_info":{"has_next_page":true,"end_cursor":"opaque/+"}}
      """;

  [Fact]
  public async Task UnavailableOnlyPageCanBeUnfollowedAndDoesNotShareTheOwnedCursor()
  {
    using var handler = new RecordingHandler([
        new(Empty.Replace("\"unavailable_list_ids\":[]", "\"unavailable_list_ids\":[\"gone\"]", StringComparison.Ordinal)),
        new("", HttpStatusCode.NoContent), new(Following)]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var model = new ListsViewModel(new VouchaApiClient(http));
    var session = new ListSession();
    var follows = Assert.IsType<ListFollows>(model.CreateFollows(session, session.Current));
    await follows.LoadAsync();
    Assert.Null(Assert.Single(follows.Rows).Name);
    await follows.ChangeAsync("gone", true);
    await follows.ChangeAsync("unrelated", false);
    await follows.ChangeAsync("gone", false);
    Assert.Empty(follows.Rows);
    Assert.True(follows.CanLoad);
    await follows.LoadAsync();
    Assert.Equal("list-2", Assert.Single(follows.Rows).Id);
    Assert.False(follows.CanLoad);
    Assert.Empty(model.Lists);
    Assert.Null(model.SelectedList);
    Assert.Collection(handler.Requests,
        r => Assert.Equal("/api/v1/lists/following?limit=25", r.PathAndQuery),
        r => Assert.Equal((HttpMethod.Delete, "/api/v1/bookmarks/list/gone/follow"), (r.Method, r.PathAndQuery)),
        r => Assert.Equal("/api/v1/lists/following?after=opaque%2F%2B&limit=25", r.PathAndQuery));
  }

  [Fact]
  public async Task FiveEmptyPagesPauseUntilManualContinuationAndFailureCanRetry()
  {
    using var handler = new RecordingHandler(Enumerable.Range(1, 5)
        .Select(i => new RecordedResponse(Empty.Replace("opaque/+", "page-" + i, StringComparison.Ordinal)))
        .Append(new("", HttpStatusCode.ServiceUnavailable)).Append(new(Following)));
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var model = new ListsViewModel(new VouchaApiClient(http));
    var session = new ListSession();
    var follows = Assert.IsType<ListFollows>(model.CreateFollows(session, session.Current));
    await follows.LoadAsync();
    Assert.Equal(5, handler.Requests.Count);
    Assert.True(follows.CanLoad);
    await follows.LoadAsync();
    Assert.Equal(UiMessageKey.NativeDotnetCsharpActionFailed, follows.LoadError);
    await follows.LoadAsync();
    Assert.Null(follows.LoadError);
    Assert.Equal(2, follows.Rows.Count);
    Assert.Equal(handler.Requests[5].PathAndQuery, handler.Requests[6].PathAndQuery);
    session.Current = new(new User("reader", null, Roles: ["moderator"]));
    Assert.Empty(follows.Rows);
    await follows.ChangeAsync("list-2", false);
    Assert.Equal(7, handler.Requests.Count);
  }

  [Fact]
  public async Task PublicListUsesItsOwnBookmarkAndPreservesStateOnRefusal()
  {
    using var handler = new RecordingHandler([
        new(UpdatedListJson.Replace("private", "public", StringComparison.Ordinal)),
        new(ApiFixtureLoader.LoadResponse("native.list-items.default")), new("""{"bookmarks":{}}"""),
        new("""{"error":{"code":"RELATION_LIMIT_REACHED"}}""", HttpStatusCode.Conflict),
        new("{}"), new("", HttpStatusCode.NoContent)]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var model = new ListsViewModel(new VouchaApiClient(http));
    using var detail = model.OpenPublicList("list-1");
    var session = new ListSession();
    Assert.Null(detail.CreateFollows(session, session.Current));
    await detail.LoadAsync(TestContext.Current.CancellationToken);
    var follows = Assert.IsType<ListFollows>(detail.CreateFollows(session, session.Current));
    await follows.LoadAsync();
    Assert.Equal("/api/v1/bookmarks/list/list-1", handler.Requests[2].PathAndQuery);
    Assert.False(follows.Followed);
    await follows.ChangeAsync("list-1", true);
    Assert.False(follows.Followed);
    Assert.Equal(UiMessageKey.SharedRelationLimitFollow, follows.ActionError("list-1"));
    await follows.ChangeAsync("list-1", true);
    Assert.True(follows.Followed);
    Assert.Null(follows.ActionError("list-1"));
    await follows.ChangeAsync("list-1", false);
    Assert.False(follows.Followed);
    Assert.Equal(HttpMethod.Put, handler.Requests[4].Method);
    Assert.Equal(HttpMethod.Delete, handler.Requests[5].Method);
    Assert.All(handler.Requests.Skip(3), r => Assert.Equal("/api/v1/bookmarks/list/list-1/follow", r.PathAndQuery));
    session.Current = new(new User("user-abc", null));
    Assert.Null(detail.CreateFollows(session, session.Current));
    await follows.ChangeAsync("list-1", true);
    Assert.Equal(6, handler.Requests.Count);
  }

  [Fact]
  public async Task AccountSwitchWhileLoadingDropsThePreviousLibrary()
  {
    var session = new ListSession();
    using var handler = new SwitchingHandler(session);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var model = new ListsViewModel(new VouchaApiClient(http));
    var follows = Assert.IsType<ListFollows>(model.CreateFollows(session, session.Current));
    await follows.LoadAsync();
    Assert.False(follows.Active);
    Assert.Empty(follows.Rows);
    Assert.Null(model.CreateFollows(session, session.Current));
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task AnotherListCanFinishBeforeFirstUnfollowAndLateErrorsStayScoped(bool switchViewer)
  {
    using var handler = new HeldUnfollowHandler();
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var model = new ListsViewModel(new VouchaApiClient(http));
    var session = new ListSession();
    var follows = Assert.IsType<ListFollows>(model.CreateFollows(session, session.Current));
    await follows.LoadAsync();
    var first = follows.ChangeAsync("gone", false);
    Assert.True(follows.Pending("gone"));
    Assert.False(follows.Pending("list-2"));
    Assert.False(follows.Loading);
    await follows.ChangeAsync("gone", false);
    await follows.ChangeAsync("list-2", false);
    Assert.Equal("gone", Assert.Single(follows.Rows).Id);
    Assert.Equal(1, handler.HeldCount);

    if (switchViewer) session.Current = new(new User("new-viewer", null));
    handler.Complete.SetResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
    await first;
    Assert.False(follows.Pending("gone"));
    Assert.Null(follows.LoadError);
    Assert.Null(follows.ActionError("list-2"));
    if (switchViewer)
    {
      Assert.Empty(follows.Rows);
      Assert.Null(follows.ActionError("gone"));
      var next = Assert.IsType<ListFollows>(model.CreateFollows(session, session.Current));
      await next.LoadAsync();
      Assert.Equal(2, next.Rows.Count);
      Assert.Null(next.ActionError("gone"));
    }
    else
    {
      Assert.Equal(UiMessageKey.NativeDotnetCsharpActionFailed, follows.ActionError("gone"));
      Assert.Equal("gone", Assert.Single(follows.Rows).Id);
    }
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task RestartLibraryReconcilesTheRemovalOnEitherSideOfTheRead(bool writeFirst)
  {
    using var handler = new HeldUnfollowHandler();
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var model = new ListsViewModel(new VouchaApiClient(http));
    var session = new ListSession();
    var follows = Assert.IsType<ListFollows>(model.CreateFollows(session, session.Current));
    await follows.LoadAsync();
    var write = follows.ChangeAsync("gone", false);
    Assert.True(follows.ShouldResumeLibrary);
    follows.RestartLibrary();
    Assert.Empty(follows.Rows);
    Assert.True(follows.CanLoad);
    Assert.True(follows.Pending("gone"));
    if (!writeFirst) await follows.LoadAsync();
    handler.Complete.SetResult(new HttpResponseMessage(HttpStatusCode.NoContent));
    await write;
    if (writeFirst) await follows.LoadAsync();
    Assert.False(follows.ShouldResumeLibrary);
    follows.RestartLibrary();
    Assert.Equal("list-2", Assert.Single(follows.Rows).Id);
    Assert.False(follows.CanLoad);
    Assert.Equal(1, handler.HeldCount);
  }

  [Theory]
  [InlineData(true, true)]
  [InlineData(true, false)]
  [InlineData(false, false)]
  public async Task UnfollowsCompleteIndependentlyAndKeepErrorsOnRestart(bool failureFirst, bool restart)
  {
    using var handler = new HeldUnfollowHandler { Other = new(TaskCreationOptions.RunContinuationsAsynchronously) };
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var model = new ListsViewModel(new VouchaApiClient(http));
    var session = new ListSession();
    var follows = Assert.IsType<ListFollows>(model.CreateFollows(session, session.Current));
    await follows.LoadAsync();
    var failure = follows.ChangeAsync("gone", false);
    var success = follows.ChangeAsync("list-2", false);
    Assert.True(follows.Pending("gone"));
    Assert.True(follows.Pending("list-2"));

    handler.Finish(failureFirst);
    await (failureFirst ? failure : success);
    Assert.Equal(!failureFirst, follows.Pending("gone"));
    Assert.Equal(failureFirst, follows.Pending("list-2"));
    Assert.Equal(failureFirst, follows.ActionError("gone") is not null);
    Assert.Null(follows.ActionError("list-2"));
    Assert.Equal(failureFirst ? 2 : 1, follows.Rows.Count);

    if (restart)
    {
      follows.RestartLibrary();
      await follows.LoadAsync();
    }
    Assert.True(follows.Pending(failureFirst ? "list-2" : "gone"));
    handler.Finish(!failureFirst);
    await (failureFirst ? success : failure);
    Assert.False(follows.Pending("list-2"));
    Assert.False(follows.Pending("gone"));
    Assert.True(follows.ShouldResumeLibrary);
    Assert.Equal(UiMessageKey.NativeDotnetCsharpActionFailed, follows.ActionError("gone"));
    Assert.Null(follows.ActionError("list-2"));
    Assert.Equal("gone", Assert.Single(follows.Rows).Id);
  }

  [Fact]
  public async Task RestartDropsErrorsOnlyWhenTheCompleteLibraryOmitsTheList()
  {
    using var handler = new RecordingHandler([
        new(Following), new("", HttpStatusCode.Conflict), new(Empty),
        new("""{"results":[],"lists":{},"unavailable_list_ids":[],"page_info":{"has_next_page":false}}""")]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var model = new ListsViewModel(new VouchaApiClient(http));
    var session = new ListSession();
    var follows = Assert.IsType<ListFollows>(model.CreateFollows(session, session.Current));
    await follows.LoadAsync();
    await follows.ChangeAsync("gone", false);
    follows.RestartLibrary();
    Assert.NotNull(follows.ActionError("gone"));
    await follows.LoadAsync();
    Assert.Null(follows.ActionError("gone"));
    Assert.False(follows.ShouldResumeLibrary);
  }

  private sealed class HeldUnfollowHandler : HttpMessageHandler
  {
    internal TaskCompletionSource<HttpResponseMessage> Complete { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal TaskCompletionSource<HttpResponseMessage>? Other { get; init; }
    internal void Finish(bool failed)
    {
      if (failed) Complete.SetResult(new HttpResponseMessage(HttpStatusCode.Conflict));
      else Other!.SetResult(new HttpResponseMessage(HttpStatusCode.NoContent));
    }

    internal int HeldCount { get; private set; }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      if (request.Method == HttpMethod.Get)
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Following) });
      if (request.RequestUri!.AbsolutePath == "/api/v1/bookmarks/list/gone/follow")
      {
        Assert.Equal(1, ++HeldCount);
        return Complete.Task;
      }
      Assert.Equal("/api/v1/bookmarks/list/list-2/follow", request.RequestUri.AbsolutePath);
      return Other?.Task ?? Task.FromResult(new HttpResponseMessage(HttpStatusCode.NoContent));
    }
  }

  private sealed class SwitchingHandler(ListSession session) : HttpMessageHandler
  {
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      Assert.Equal("reader", Assert.Single(request.Headers.GetValues("X-Expected-Viewer-Id")));
      session.Current = SessionSnapshot.Anonymous;
      return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Following) });
    }
  }

  private sealed class ListSession : ISessionStore
  {
    public SessionSnapshot Current { get; set; } = new(new User("reader", null));
    public event EventHandler<SessionChangedEventArgs>? SessionChanged { add { } remove { } }
    public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task SignOutAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
  }
}
