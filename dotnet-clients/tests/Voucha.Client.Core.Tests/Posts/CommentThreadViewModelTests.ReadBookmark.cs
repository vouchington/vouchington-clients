using System.Net;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Posts;
using Xunit;

namespace Voucha.Client.Core.Tests.Posts;

public sealed partial class CommentThreadViewModelTests
{
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task PostReadWriteIsBoundToOpeningViewerAndCannotOverlap(bool replaceSession)
  {
    var root = NewPost("70000000-0000-7000-8000-000000005541", postType: "discussion");
    var refresh = new TaskCompletionSource<PostThreadResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
    var service = new RecordingPostsService
    {
      AncestorsResponseFactory = () => refresh.Task,
      RootResponse = new PostResponse(root),
      DescendantsResponse = MakeThreadResponse(),
    };
    var thread = new CommentThreadViewModel(service, "slug", "viewer");
    var token = TestContext.Current.CancellationToken;
    await thread.LoadAsync(token);
    var session = new BookmarkSession();
    using var handler = new PendingBookmarkHandler();
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var model = Assert.IsType<PostReadBookmark>(
        PostReadBookmark.ForDetail(thread, session, session.Current, new VouchaApiClient(http)));
    var opening = model.OpenAsync();
    await handler.Started.Task.WaitAsync(token);
    Assert.True(model.Pending);
    await model.OpenAsync();
    await model.MarkUnreadAsync();
    Assert.Equal(["viewer"], handler.Viewers);
    var reload = thread.LoadPermalinkAsync("reply", token);
    Assert.Null(thread.RootPost);
    if (replaceSession) session.Current = session.Current with { NativeSessionEpoch = 1 };
    handler.Release.SetResult();
    await opening;
    refresh.SetResult(MakeThreadResponse(root, NewPost("reply", parentId: root.Id)));
    await reload;
    Assert.False(model.Pending);
    Assert.Equal(!replaceSession, model.Read);
    await model.MarkUnreadAsync();
    await model.OpenAsync();
    Assert.False(model.Read);
    Assert.Equal(replaceSession ? new[] { "viewer" } : new[] { "viewer", "viewer" }, handler.Viewers);
  }

  [Theory]
  [InlineData(true, true)]
  [InlineData(true, false)]
  [InlineData(false, true)]
  [InlineData(false, false)]
  public async Task PostReadSessionFailurePreservesThePriorMark(bool alreadyRead, bool unauthorized)
  {
    var root = NewPost("70000000-0000-7000-8000-000000005541", postType: "discussion");
    var service = new RecordingPostsService
    {
      RootResponse = new PostResponse(root, Bookmarks: new Dictionary<string, IReadOnlyDictionary<string, bool>>
      {
        [root.Id] = new Dictionary<string, bool> { ["read"] = alreadyRead },
      }),
      DescendantsResponse = MakeThreadResponse(),
    };
    var thread = new CommentThreadViewModel(service, root.Id, "viewer");
    await thread.LoadAsync(TestContext.Current.CancellationToken);
    var session = new BookmarkSession();
    using var handler = new FailedBookmarkHandler(unauthorized);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var model = Assert.IsType<PostReadBookmark>(
        PostReadBookmark.ForDetail(thread, session, session.Current, new VouchaApiClient(http)));
    await model.OpenAsync();
    if (alreadyRead) await model.MarkUnreadAsync();
    Assert.False(model.Pending);
    Assert.Equal(UiMessageKey.NativeDotnetCsharpActionFailed, model.Failure);
    Assert.Equal(alreadyRead, model.Read);
  }

  [Theory]
  [InlineData(HttpStatusCode.Forbidden)]
  [InlineData(HttpStatusCode.TooManyRequests)]
  [InlineData(HttpStatusCode.ServiceUnavailable)]
  public async Task FailedAutomaticReadOnlyUsesKnownRefusalMessages(HttpStatusCode status)
  {
    var root = NewPost("70000000-0000-7000-8000-000000005541", postType: "discussion");
    var service = new RecordingPostsService { RootResponse = new(root), DescendantsResponse = MakeThreadResponse() };
    var thread = new CommentThreadViewModel(service, root.Id, "viewer");
    await thread.LoadAsync(TestContext.Current.CancellationToken);
    var session = new BookmarkSession();
    using var handler = new Api.RecordingHandler("""{"code":"STAFF_MFA_REQUIRED","message":"private detail"}""", status);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var model = Assert.IsType<PostReadBookmark>(
        PostReadBookmark.ForDetail(thread, session, session.Current, new VouchaApiClient(http)));
    await model.OpenAsync();
    Assert.False(model.Read);
    Assert.Equal(status switch
    {
      HttpStatusCode.Forbidden => UiMessageKey.SharedStaffMfaBannerBody,
      HttpStatusCode.TooManyRequests => UiMessageKey.SharedRateLimitRetryLater,
      _ => UiMessageKey.NativeDotnetCsharpActionFailed,
    }, model.Failure);
  }

  private sealed class FailedBookmarkHandler(bool unauthorized) : HttpMessageHandler
  {
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        Task.FromException<HttpResponseMessage>(unauthorized ? new UnauthorizedAccessException() : new InvalidDataException());
  }

  private sealed class PendingBookmarkHandler : HttpMessageHandler
  {
    public List<string> Viewers { get; } = [];
    public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      Viewers.Add(request.Headers.GetValues("X-Expected-Viewer-Id").Single());
      Started.TrySetResult();
      await Release.Task.WaitAsync(cancellationToken);
      return new HttpResponseMessage(HttpStatusCode.NoContent);
    }
  }

  private sealed class BookmarkSession : ISessionStore
  {
    public event EventHandler<SessionChangedEventArgs>? SessionChanged { add { } remove { } }
    public SessionSnapshot Current { get; set; } = new(new User("viewer", "viewer"));
    public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task SignOutAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
  }
}
