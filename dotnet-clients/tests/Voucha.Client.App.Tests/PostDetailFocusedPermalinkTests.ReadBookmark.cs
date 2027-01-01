using System.Net;
using Microsoft.Maui.Controls;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Posts;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.App.Tests;

public sealed partial class PostDetailFocusedPermalinkTests
{
  private const string ReadPostId = "70000000-0000-7000-8000-000000005541";
  private const string ReadPath = "/api/v1/bookmarks/post/" + ReadPostId + "/read";

  private static PostDetailPageBinding ReadDetail(SessionStore session, bool read = false, string? review = null)
  {
    var post = new Post(ReadPostId, "discussion", null, "Text", "author");
    var response = new PostResponse(post, Bookmarks: new Dictionary<string, IReadOnlyDictionary<string, bool>>
    {
      [post.Id] = new Dictionary<string, bool> { ["save"] = true, ["view"] = true, ["read"] = read },
    }, CommunityReviewState: review);
    var service = new ThreadService(response, Response([]), Response([]));
    return new PostDetailPageBinding(new CommentThreadViewModel(service, "post-slug", session.Current.Identity?.Id), session);
  }

  [Fact]
  public async Task OpenedPostUsesCanonicalIdAndReloadDoesNotUndoExplicitUnread()
  {
    PrepareCollapseResources();
    using var copy = UiCopy.PushLocalization(UiLocalization.English);
    var key = UiMessageKey.SharedReadBookmarkMarkUnread;
    Application.Current!.Resources[key.Value] = UiCopy.Localize(key);
    var session = new SessionStore(new(new User("reader", "reader")));
    var binding = ReadDetail(session);
    using var handler = new RecordingHandler([new("""{"bookmark":{}}"""), new("", HttpStatusCode.NoContent)]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var focused = false;
    var panel = new PostReadPanel(binding.ViewModel, session, new VouchaApiClient(http), () => focused = true);
    var page = new PostDetailPage { BindingContext = binding };
    page.FindByName<ContentView>("PostReadHost").Content = panel;
    Task? opening = null;
    binding.DetailOpened = viewer => opening = panel.OpenAsync(viewer);
    await binding.LoadAsync(cancellationToken: TestContext.Current.CancellationToken);
    await opening!;
    var button = Assert.Single(panel.Children.OfType<Button>());
    Assert.Equal("Mark unread", button.Text);
    button.SendClicked();
    await PageTestWait.WaitUntilAsync(() => focused);
    await binding.LoadAsync(cancellationToken: TestContext.Current.CancellationToken);
    await opening!;
    Assert.Empty(panel.Children);
    Assert.Equal([HttpMethod.Put, HttpMethod.Delete], handler.Requests.Select(request => request.Method));
    Assert.All(handler.Requests, request => Assert.Equal(ReadPath, request.PathAndQuery));
    Assert.True(binding.ViewModel.RootBookmarks[ReadPostId]["save"]);
  }

  [Theory]
  [InlineData(HttpStatusCode.Forbidden, "STAFF_MFA_REQUIRED")]
  [InlineData(HttpStatusCode.TooManyRequests, "UNKNOWN")]
  [InlineData(HttpStatusCode.Conflict, "UNKNOWN")]
  [InlineData(HttpStatusCode.ServiceUnavailable, "STAFF_MFA_REQUIRED")]
  public async Task AlreadyReadSkipsPutAndRefusalKeepsUnreadAvailable(HttpStatusCode status, string code)
  {
    PrepareCollapseResources();
    using var copy = UiCopy.PushLocalization(UiLocalization.English);
    var session = new SessionStore(new(new User("reader", "reader")));
    var binding = ReadDetail(session, read: true);
    await binding.LoadAsync(cancellationToken: TestContext.Current.CancellationToken);
    var key = status switch
    {
      HttpStatusCode.Forbidden => UiMessageKey.SharedStaffMfaBannerBody,
      HttpStatusCode.TooManyRequests => UiMessageKey.SharedRateLimitRetryLater,
      _ => UiMessageKey.NativeDotnetCsharpActionFailed,
    };
    Application.Current!.Resources[key.Value] = UiCopy.Localize(key);
    using var handler = new RecordingHandler($$"""{"code":"{{code}}","message":"private detail"}""", status);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var panel = new PostReadPanel(binding.ViewModel, session, new VouchaApiClient(http), () => Assert.Fail("Unread failed"));
    await panel.OpenAsync(session.Current);
    Assert.Empty(handler.Requests);
    Assert.Single(panel.Children.OfType<Button>()).SendClicked();
    await PageTestWait.WaitUntilAsync(() => panel.Children.OfType<Label>().Any());
    Assert.Equal(UiCopy.Localize(key), Assert.Single(panel.Children.OfType<Label>()).Text);
    Assert.True(Assert.Single(panel.Children.OfType<Button>()).IsEnabled);
    Assert.Equal(HttpMethod.Delete, Assert.Single(handler.Requests).Method);
    session.SetCurrent(SessionSnapshot.Anonymous);
    panel.Render();
    Assert.Empty(panel.Children);
  }

  private sealed class HeldUnreadRetry : HttpMessageHandler
  {
    private int attempts;
    public int Attempts => Volatile.Read(ref attempts);
    public TaskCompletionSource<HttpResponseMessage> Response { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      Assert.Equal(HttpMethod.Delete, request.Method);
      if (Interlocked.Increment(ref attempts) == 1)
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.TooManyRequests) { Content = new StringContent("{}") });
      return Response.Task.WaitAsync(cancellationToken);
    }
  }

  [Fact]
  public async Task RetryingUnreadClearsTheWarningWhileTheButtonIsDisabled()
  {
    PrepareCollapseResources();
    using var copy = UiCopy.PushLocalization(UiLocalization.English);
    var key = UiMessageKey.SharedRateLimitRetryLater;
    Application.Current!.Resources[key.Value] = UiCopy.Localize(key);
    var session = new SessionStore(new(new User("reader", "reader")));
    var binding = ReadDetail(session, read: true);
    await binding.LoadAsync(cancellationToken: TestContext.Current.CancellationToken);
    using var handler = new HeldUnreadRetry();
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var focused = false;
    var panel = new PostReadPanel(binding.ViewModel, session, new VouchaApiClient(http), () => focused = true);
    await panel.OpenAsync(session.Current);
    Button Unread() => Assert.Single(panel.Children.OfType<Button>());
    Unread().SendClicked();
    await PageTestWait.WaitUntilAsync(() => panel.Children.OfType<Label>().Any());
    Assert.Equal(UiCopy.Localize(key), Assert.Single(panel.Children.OfType<Label>()).Text);

    Unread().SendClicked();
    try
    {
      await PageTestWait.WaitUntilAsync(() => handler.Attempts == 2);
      Assert.Empty(panel.Children.OfType<Label>());
      Assert.False(Unread().IsEnabled);
      Unread().SendClicked();
      Assert.False(focused);
    }
    finally
    {
      handler.Response.SetResult(new HttpResponseMessage(HttpStatusCode.NoContent));
    }
    await PageTestWait.WaitUntilAsync(() => focused);
    Assert.Empty(panel.Children);
    Assert.Equal(2, handler.Attempts);
  }

  [Fact]
  public async Task NoPostReadForUnpublishedSuspendedAbsentOrChangedViewer()
  {
    var session = new SessionStore(new(new User("reader", "reader")));
    using var handler = new RecordingHandler("{}");
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var client = new VouchaApiClient(http);
    var held = ReadDetail(session, review: "automod_held");
    await held.LoadAsync(cancellationToken: TestContext.Current.CancellationToken);
    Assert.Null(PostReadBookmark.ForDetail(held.ViewModel, session, session.Current, client));
    var detail = ReadDetail(session);
    var initial = session.Current;
    await detail.LoadAsync(cancellationToken: TestContext.Current.CancellationToken);
    session.SetCurrent(new(new User("reader", "reader", SuspendedAt: DateTimeOffset.UtcNow)));
    Assert.Null(PostReadBookmark.ForDetail(detail.ViewModel, session, session.Current, client));
    session.SetCurrent(SessionSnapshot.Anonymous);
    Assert.Null(PostReadBookmark.ForDetail(detail.ViewModel, session, session.Current, client));
    session.SetCurrent(new(new User("other", "other")));
    Assert.Null(PostReadBookmark.ForDetail(detail.ViewModel, session, initial, client));
    Assert.Empty(handler.Requests);
  }
}
