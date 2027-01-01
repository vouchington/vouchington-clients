using System.Net;
using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Posts;

public sealed class PostReadBookmark
{
  private readonly ISessionStore session;
  private readonly CommentThreadViewModel thread;
  private readonly SessionSnapshot viewer;
  private readonly VouchaApiClient client;
  private readonly string postId;

  private PostReadBookmark(CommentThreadViewModel thread, ISessionStore session, SessionSnapshot viewer, VouchaApiClient client)
  {
    this.thread = thread;
    this.session = session;
    this.viewer = viewer;
    this.client = client;
    postId = thread.RootPost!.Id;
    Read = thread.RootBookmarks.GetValueOrDefault(postId)?.GetValueOrDefault("read") == true;
  }

  public static PostReadBookmark? ForDetail(
      CommentThreadViewModel thread, ISessionStore session, SessionSnapshot viewer, VouchaApiClient client)
  {
    ArgumentNullException.ThrowIfNull(thread);
    ArgumentNullException.ThrowIfNull(session);
    ArgumentNullException.ThrowIfNull(viewer);
    ArgumentNullException.ThrowIfNull(client);
    return Eligible(thread, session, viewer) ? new(thread, session, viewer, client) : null;
  }

  private static bool Eligible(CommentThreadViewModel thread, ISessionStore session, SessionSnapshot viewer) =>
      viewer.Identity is { Id.Length: > 0, SuspendedAt: null } && viewer.Identity.Id == thread.CurrentUserId
      && session.Current.MemberBinding == viewer.MemberBinding && session.Current.Identity?.SuspendedAt is null
      && !thread.IsRootUnpublished && thread.RootPost is { PostType: not (null or "comment"), DeletedAt: null } post
      && !CommentPlaceholder.IsPlaceholder(post) && Guid.TryParse(post.Id, out _);

  public bool Active => Eligible(thread, session, viewer) && thread.RootPost?.Id == postId;
  public bool Read { get; private set; }
  public bool Pending { get; private set; }
  public UiMessageKey? Failure { get; private set; }

  private bool opened;

  public Task OpenAsync()
  {
    if (opened || !Active) return Task.CompletedTask;
    opened = true;
    return SetAsync(true);
  }

  public Task MarkUnreadAsync() => SetAsync(false);

  private async Task SetAsync(bool read)
  {
    if (!Active || Pending || Read == read) return;
    Pending = true;
    Failure = null;
    try
    {
      var endpoint = read ? VouchaApiEndpoints.MarkPostRead(postId) : VouchaApiEndpoints.MarkPostUnread(postId);
      await client.SendAsync(endpoint with
      {
        Headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["X-Expected-Viewer-Id"] = viewer.Identity!.Id },
        ExpectedSessionEpoch = viewer.NativeSessionEpoch,
      }).ConfigureAwait(true);
      // A refresh temporarily clears RootPost. Keep the receipt on its original
      // model and only render it when the same viewer and root are active again.
      if (session.Current.MemberBinding == viewer.MemberBinding) Read = read;
    }
    catch (Exception ex) when (ex is HttpRequestException or IOException or OperationCanceledException
        or JsonException or UnauthorizedAccessException or InvalidDataException)
    {
      if (Active) Failure = ex switch
      {
        VouchaApiException { StatusCode: HttpStatusCode.TooManyRequests } => UiMessageKey.SharedRateLimitRetryLater,
        VouchaApiException { StatusCode: HttpStatusCode.Forbidden, IsStaffMfaRequired: true } => UiMessageKey.SharedStaffMfaBannerBody,
        _ => UiMessageKey.NativeDotnetCsharpActionFailed,
      };
    }
    finally { Pending = false; }
  }
}
