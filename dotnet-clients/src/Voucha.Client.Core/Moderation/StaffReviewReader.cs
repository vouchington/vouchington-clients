using System.Net;
using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Pagination;

namespace Voucha.Client.Core.Moderation;

public sealed class StaffReviewAccess
{
  private readonly (string? AccountId, long Epoch) owner;
  private readonly string? viewerId;

  public StaffReviewAccess(VouchaApiClient client, ISessionStore sessions, string? viewerId)
  {
    ArgumentNullException.ThrowIfNull(sessions);
    Sessions = sessions;
    Client = client;
    owner = sessions.Current.MemberBinding;
    this.viewerId = viewerId;
  }

  internal VouchaApiClient Client { get; }
  internal long Epoch => owner.Epoch;
  public ISessionStore Sessions { get; }
  public bool Authorized => Allows(Sessions.Current);
  public bool Allows(SessionSnapshot snapshot) => snapshot?.Identity is { } identity &&
      identity.Id == viewerId && snapshot.MemberBinding == owner && !snapshot.IsStaffMfaRequired &&
      identity.Roles?.Any(role => role is "administrator" or "moderator") == true;
}

public sealed record StaffReviewEntry(
    string Id, string? DisplayName, string? Username, bool? Deleted, DateTimeOffset At,
    string? Community = null, string? Body = null, string? NoticeId = null, string? ImageId = null);

public sealed class StaffReviewReader
{
  private readonly StaffReviewAccess access;
  private readonly string? userId;
  private readonly CursorPaginationState<StaffReviewEntry, string> pages = new(row => row.Id);
  private readonly HashSet<string> cursors = new(StringComparer.Ordinal);

  public StaffReviewReader(StaffReviewAccess access, string? userId)
  {
    this.access = access;
    this.userId = userId;
  }

  public IReadOnlyList<StaffReviewEntry> Rows => access.Authorized ? pages.Items : [];
  public bool Clipped { get; private set; }
  public bool IsLoading => pages.IsLoading;
  public bool HasMore => access.Authorized && pages.HasMore && !Denied;
  public bool Denied { get; private set; }
  public bool Failed => pages.LastError is not null;
  public UiMessageKey Title => userId is null ? UiMessageKey.NativeCopyrightNoticesStaydownMatches :
      UiMessageKey.ExtractedModerationUserModNotesPanelModeratorNotes2a4b5ed6;
  public UiMessageKey Empty => userId is null ? UiMessageKey.NativeCopyrightNoticesNoMatches :
      UiMessageKey.NativeModerationNoModeratorNotes;

  public void Clear()
  {
    pages.Reset();
    cursors.Clear();
    Clipped = false;
    Denied = false;
  }

  public async Task LoadMoreAsync(CancellationToken token)
  {
    if (!access.Authorized)
    {
      Clear();
      return;
    }
    if (Denied || token.IsCancellationRequested) return;
    var request = pages.BeginNextPage();
    while (request is not null)
    {
      try
      {
        var page = userId is null
            ? await MatchesAsync(request.Cursor, token).ConfigureAwait(true)
            : await NotesAsync(userId, request.Cursor, token).ConfigureAwait(true);
        if (!pages.IsCurrent(request)) return;
        token.ThrowIfCancellationRequested();
        if (!access.Authorized)
        {
          Clear();
          return;
        }
        if (page.More && (string.IsNullOrWhiteSpace(page.Cursor) || !cursors.Add(page.Cursor)))
          throw new InvalidDataException();
        Clipped |= page.Clipped;
        pages.Complete(request, page.Rows, page.Cursor, page.More);
      }
      catch (Exception error) when (error is HttpRequestException or IOException or InvalidDataException or
          OperationCanceledException or JsonException)
      {
        if (!pages.IsCurrent(request)) return;
        if (!access.Authorized) Clear();
        else if (error is HttpRequestException { StatusCode: HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden })
        {
          Clear();
          Denied = true;
        }
        else if (token.IsCancellationRequested) pages.Cancel(request);
        else pages.Fail(request, nameof(LoadMoreAsync));
        return;
      }
      request = pages.ContinueThroughEmptyPage();
    }
  }

  private sealed record Page(StaffReviewEntry[] Rows, string? Cursor, bool More, bool Clipped = false);

  private async Task<Page> NotesAsync(string id, string? after, CancellationToken token)
  {
    var response = await access.Client.SendAsync<UserModerationNotesResponse>(
        VouchaApiEndpoints.UserModerationNotes(id, after, 20) with { ExpectedSessionEpoch = access.Epoch }, token)
        .ConfigureAwait(true);
    if (response is not { Notes: { } notes, PageInfo: { } info } ||
        notes.Any(note => note is null || note.TargetUserId != id || string.IsNullOrWhiteSpace(note.Id)))
      throw new InvalidDataException();
    return new([.. notes.Where(note => note.DeletedAt is null).Select(note =>
        new StaffReviewEntry(note.Id, note.AuthorDisplayName, note.AuthorUsername, note.AuthorIsDeleted,
            note.CreatedAt, note.CommunityName, note.Body))], info.HasNextPage && notes.Count > 0 ? notes[^1].Id : null,
        info.HasNextPage);
  }

  private async Task<Page> MatchesAsync(string? after, CancellationToken token)
  {
    var response = await access.Client.SendAsync<CopyrightStaffQueueResponse>(
        VouchaApiEndpoints.CopyrightStaffQueue(after, 20) with { ExpectedSessionEpoch = access.Epoch }, token)
        .ConfigureAwait(true);
    if (response is not { CopyrightNotices: { } notices, PageInfo: { } info } ||
        notices.Any(notice => notice?.StaydownMatches is null ||
            notice.StaydownMatches.Any(match => string.IsNullOrWhiteSpace(match?.Id))))
      throw new InvalidDataException();
    return new([.. notices.SelectMany(notice => notice.StaydownMatches.Select(match =>
        new StaffReviewEntry(match.Id, null, match.UploadedByUsername, match.UploadedByIsDeleted,
            match.MatchedAt, NoticeId: notice.Id, ImageId: match.ImageId)))], info.EndCursor, info.HasNextPage, notices.Any(notice => notice.StaydownMatchesHasMore));
  }
}
