using System.Net;
using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Navigation;
using Voucha.Client.Core.Posts;
using Voucha.Client.Core.Tags;
using Voucha.Client.Core.Pagination;

namespace Voucha.Client.Core.Lists;

public sealed record FollowedFeedRow(
    string Id, string ListId, UiText ListName, UiText Title, Uri Target, string EntityId, bool IsPost, bool InitiallyRead,
    string? Html, string? Summary, PostRow? Post, int? Comments, bool CommentsCapped,
    RssFeedItemElection? ArticleElection, ElectionVoteChoice? ArticleChoice);

public sealed class FollowedListFeed
{
  private ReaderPageSettings? settings;
  private readonly ListFollows library;
  private readonly TimeProvider clock;
  private readonly VouchaApiClient client;
  private readonly CursorPaginationState<FollowedFeedRow, string> pages = new(row => row.Id);
  private readonly HashSet<string> visited = new(StringComparer.Ordinal);
  private readonly HashSet<string> unread = new(StringComparer.Ordinal);
  private readonly HashSet<string> pending = new(StringComparer.Ordinal);
  private readonly Dictionary<string, UiText> errors = new(StringComparer.Ordinal);

  internal FollowedListFeed(ListFollows library, VouchaApiClient client, TimeProvider clock)
  {
    this.library = library;
    this.clock = clock;
    this.client = client;
  }

  public bool Active => library.Active && library.Feed == this;
  public IReadOnlyList<FollowedFeedRow> Rows => Active ? pages.Items : [];
  public bool Loading { get; private set; }
  public bool HasMore => Active && pages.HasMore;
  public UiText? LoadError { get; private set; }
  public bool Started { get; private set; }

  public async Task LoadAsync(bool inline = false)
  {
    if (!HasMore || Loading) return;
    Loading = Started = true;
    LoadError = null;
    var request = pages.BeginNextPage();
    try
    {
      if (settings is null)
      {
        settings = await ReaderPageSettings.LoadAsync(client, CancellationToken.None).ConfigureAwait(true);
        pages.SetEmptyPageLimit(settings.EmptyPageLimit);
      }
      while (request is not null && Active)
      {
        var page = await client.SendAsync<FollowedListFeedResponse>(
            library.Scoped(VouchaApiEndpoints.FollowedListFeed(request.Cursor, settings.PageSize(inline)))).ConfigureAwait(true);
        if (!Active) return;
        if (page?.PageInfo is not { } info || page.Results is null || page.ListItems is null
            || page.RssFeedItems is null || page.Posts is null) throw new InvalidDataException();
        if (info.HasMorePages && (string.IsNullOrWhiteSpace(info.EndCursor) || !visited.Add(info.EndCursor)))
          throw new InvalidDataException();
        pages.Complete(request, Project(page), info.EndCursor, info.HasMorePages);
        request = pages.ContinueThroughEmptyPage();
      }
    }
    catch (Exception ex) when (Expected(ex))
    {
      if (request is not null) pages.Cancel(request);
      if (Active) LoadError = Failure(ex);
    }
    finally { Loading = false; }
  }

  private static bool MatchesPost(Post post, string path)
  {
    var parts = path.Split('/');
    if (parts.Length is not (3 or 5) || parts[0].Length != 0 || parts[^1] != post.Id
        || !TagManagementRoutes.PostTypes.Contains(parts[1], StringComparer.Ordinal)) return false;
    if (parts.Length == 3) return post.PostType != "comment";
    return post.PostType is null or "comment" && parts[3] == "comment" && parts[2].Length > 0
        && (post.RootId is null || parts[2] == post.RootId)
        && parts[2].All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '-' or '_');
  }

  private static IEnumerable<FollowedFeedRow> Project(FollowedListFeedResponse page)
  {
    foreach (var reference in page.Results)
    {
      if (reference?.Id is not { Length: > 0 } id || !page.ListItems.TryGetValue(id, out var entry)
          || entry is not { EntityId.Length: > 0, ListId.Length: > 0, ListName.Length: > 0, Path.Length: > 0 }
          || entry.Id != id || entry.ItemType is not ("post" or "rss_feed_item")
          || !entry.EntityId.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '-' or '_')
          || page.Bookmarks?.GetValueOrDefault(entry.EntityId)?.Hide == true
          || !NotificationTargetPolicy.TryResolve(entry.Path, out var target) || !target.IsInternalAppLink) continue;
      var isPost = entry.ItemType == "post";
      var key = entry.EntityId;
      string? title;
      string? html;
      string? summary;
      PostRow? card = null;
      PostMetrics? metrics = null;
      if (isPost)
      {
        if (page.Posts.GetValueOrDefault(key) is not { DeletedAt: null } post || post.Id != key
            || !MatchesPost(post, entry.Path)) continue;
        card = PostRows.From(post, page.PostElections, page.ElectionVotes, page.Bookmarks);
        if (!card.ShowBodyContent) continue;
        metrics = page.PostsMetrics?.GetValueOrDefault(key);
        (title, html, summary) = (post.Title, card.BodyHtml, card.Body);
      }
      else
      {
        if (entry.Path != $"/news?rss_item={key}" || page.RssFeedItems.GetValueOrDefault(key) is not { } item
            || item.Id != key) continue;
        (title, html, summary) = (item.Data?.Title, page.RssFeedItemContentHtml?.GetValueOrDefault(key), item.Data?.Description);
      }
      if (string.IsNullOrWhiteSpace(title)) title = entry.EntityLabel;
      yield return new(id, entry.ListId, UiText.UserContent(entry.ListName),
          string.IsNullOrWhiteSpace(title) ? UiText.Localized(UiMessageKey.NativeSwiftModerationReportsReviewQueueUntitledPost)
              : UiText.UserContent(title),
          target.Uri, entry.EntityId, isPost, page.Bookmarks?.GetValueOrDefault(entry.EntityId)?.Read ?? entry.IsRead,
          html, summary, card, metrics?.Count?.Descendants, metrics?.CountCapped.Descendants == true,
          isPost ? null : page.RssFeedItemElections?.GetValueOrDefault(key),
          isPost ? null : page.ElectionVotes?.GetValueOrDefault(key)?.Choice);
    }
  }

  public bool IsRead(FollowedFeedRow row)
  {
    ArgumentNullException.ThrowIfNull(row);
    return row.InitiallyRead && !unread.Contains(row.EntityId);
  }

  public bool Pending(FollowedFeedRow row)
  {
    ArgumentNullException.ThrowIfNull(row);
    return pending.Contains(row.EntityId);
  }

  public UiText? Error(FollowedFeedRow row)
  {
    ArgumentNullException.ThrowIfNull(row);
    return errors.TryGetValue(row.EntityId, out var error) ? error : null;
  }

  public async Task MarkUnreadAsync(FollowedFeedRow row)
  {
    ArgumentNullException.ThrowIfNull(row);
    if (!Rows.Contains(row) || !IsRead(row) || !pending.Add(row.EntityId)) return;
    errors.Remove(row.EntityId);
    try
    {
      var endpoint = row.IsPost ? VouchaApiEndpoints.MarkPostUnread(row.EntityId)
          : VouchaApiEndpoints.MarkRssFeedItemUnread(row.EntityId);
      await client.SendAsync(library.Scoped(endpoint)).ConfigureAwait(true);
      if (Active) unread.Add(row.EntityId);
    }
    catch (Exception ex) when (Expected(ex))
    {
      if (Active) errors[row.EntityId] = Failure(ex);
    }
    finally { pending.Remove(row.EntityId); }
  }

  private static bool Expected(Exception ex) => ex is HttpRequestException or IOException or JsonException
      or OperationCanceledException or InvalidDataException or UnauthorizedAccessException;

  private UiText Failure(Exception ex)
  {
    if (ex is VouchaApiException { StatusCode: HttpStatusCode.Forbidden, IsStaffMfaRequired: true })
      return UiText.Localized(UiMessageKey.SharedStaffMfaBannerBody);
    if (ex is not VouchaApiException { StatusCode: HttpStatusCode.TooManyRequests } limited)
      return UiText.Localized(UiMessageKey.NativeDotnetCsharpActionFailed);
    var when = limited.PostingRetryDeadline(clock.GetUtcNow());
    var reason = UiText.Localized(UiMessageKey.SharedRateLimitRetryLater);
    return when is { } retry
        ? UiText.Joined(" ", [reason, UiText.Localized(UiMessageKey.SharedContributionRetryAt, ("wait", retry.LocalDateTime))])
        : reason;
  }
}
