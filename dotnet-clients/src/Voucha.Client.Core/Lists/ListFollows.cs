using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Pagination;

namespace Voucha.Client.Core.Lists;

public sealed record ListFollowRow(string Id, UiText? Name);

/// <summary>A single viewer's followed library, or the bookmark on one public detail.</summary>
public sealed class ListFollows
{
  private readonly VouchaApiClient client;
  private readonly ISessionStore session;
  private readonly SessionSnapshot viewer;
  private readonly CursorPaginationState<ListFollowRow, string> pages = new(row => row.Id);
  private readonly HashSet<string> visited = new(StringComparer.Ordinal);
  private readonly HashSet<string> removed = new(StringComparer.OrdinalIgnoreCase);

  private readonly HashSet<string> pending = new(StringComparer.OrdinalIgnoreCase);
  private readonly Dictionary<string, UiMessageKey> errors = new(StringComparer.OrdinalIgnoreCase);

  private ListFollows(VouchaApiClient client, ISessionStore session, SessionSnapshot viewer, string? id)
  {
    this.client = client;
    this.session = session;
    this.viewer = viewer;
    PublicId = id;
  }

  internal static ListFollows? Create(
      VouchaApiClient client, ISessionStore session, SessionSnapshot viewer, string? requested, UserList? list)
  {
    if (viewer.Identity is not { Id.Length: > 0, SuspendedAt: null } user || viewer.IsStaffMfaRequired) return null;
    if (requested is not null && (list is not { Visibility: "public", RemovedAt: null, OwnerUserId.Length: > 0 }
        || !string.Equals(requested, list.Id, StringComparison.OrdinalIgnoreCase)
        || string.Equals(list.OwnerUserId, user.Id, StringComparison.OrdinalIgnoreCase))) return null;
    var model = new ListFollows(client, session, viewer, requested is null ? null : list!.Id);
    return model.Active ? model : null;
  }

  public bool Active => session.Current.MemberBinding == viewer.MemberBinding
      && session.Current.Identity is { SuspendedAt: null } user && !session.Current.IsStaffMfaRequired
      && (user.Roles ?? []).SequenceEqual(viewer.Identity!.Roles ?? []);

  public string? PublicId { get; }
  public bool? Followed { get; private set; }
  public bool Loading { get; private set; }
  public UiMessageKey? LoadError { get; private set; }
  public bool Pending(string id) => Active && pending.Contains(id);
  public UiMessageKey? ActionError(string id) => Active && errors.TryGetValue(id, out var error) ? error : null;
  public bool CanLoad => Active && (PublicId is null ? pages.HasMore : Followed is null);
  public IReadOnlyList<ListFollowRow> Rows => Active ? pages.Items : [];

  public bool ShouldResumeLibrary => Active && PublicId is null && (pending.Count > 0 || errors.Count > 0);

  public void RestartLibrary()
  {
    if (!ShouldResumeLibrary || Loading) return;
    pages.Reset();
    visited.Clear();
    removed.Clear();
  }

  public FollowedListFeed? Feed { get; private set; }

  public FollowedListFeed? OpenFeed(TimeProvider? clock = null) => Active && PublicId is null
      ? Feed ??= new FollowedListFeed(this, client, clock ?? TimeProvider.System) : null;

  public Task LoadAsync() => CanLoad ? RunAsync(null, ReadAsync) : Task.CompletedTask;

  private async Task ReadAsync()
  {
    if (PublicId is not null)
    {
      var snapshot = await client.SendAsync<EntityBookmarksResponse>(
          Scoped(VouchaApiEndpoints.EntityBookmarks("list", PublicId))).ConfigureAwait(true);
      if (Active) Followed = (snapshot.Bookmarks ?? throw new InvalidDataException()).Follow == true;
      return;
    }

    var request = pages.BeginNextPage();
    while (request is not null && Active)
    {
      try
      {
        var page = await client.SendAsync<FollowedListsResponse>(
            Scoped(VouchaApiEndpoints.FollowedLists(request.Cursor))).ConfigureAwait(true);
        if (!Active) return;
        if (page is not { PageInfo: { } info, Results: not null, Lists: not null, UnavailableListIds: not null })
          throw new InvalidDataException();
        if (info.HasMorePages && (string.IsNullOrWhiteSpace(info.EndCursor) || !visited.Add(info.EndCursor)))
          throw new InvalidDataException();
        pages.Complete(request, Project(page), info.EndCursor, info.HasMorePages);
      }
      catch
      {
        pages.Cancel(request);
        throw;
      }
      request = pages.ContinueThroughEmptyPage();
    }
    if (!pages.HasMore && errors.Count > 0)
    {
      var current = pages.Items.Select(row => row.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
      foreach (var id in errors.Keys.Where(id => !current.Contains(id)).ToArray()) errors.Remove(id);
    }
  }

  private IEnumerable<ListFollowRow> Project(FollowedListsResponse page)
  {
    foreach (var reference in page.Results)
    {
      if (reference?.Id is not { Length: > 0 } id || removed.Contains(id)
          || !page.Lists.TryGetValue(id, out var list)
          || list is not { Visibility: "public", RemovedAt: null, Name.Length: > 0, OwnerUserId.Length: > 0 }
          || list.Id != id || list.OwnerUserId == viewer.Identity!.Id) continue;
      yield return new(id, UiText.UserContent(list.Name));
    }
    foreach (var id in page.UnavailableListIds)
    {
      if (!string.IsNullOrWhiteSpace(id) && !removed.Contains(id)) yield return new(id, null);
    }
  }

  public Task ChangeAsync(string id, bool follow)
  {
    if (PublicId is null ? follow || !Rows.Any(row => row.Id == id) : id != PublicId || Followed != !follow)
      return Task.CompletedTask;
    return RunAsync(id, async () =>
    {
      var endpoint = follow
          ? VouchaApiEndpoints.Bookmark("list", id, "follow")
          : VouchaApiEndpoints.Unbookmark("list", id, "follow");
      await client.SendAsync(Scoped(endpoint)).ConfigureAwait(true);
      if (!Active) return;
      if (PublicId is not null) Followed = follow;
      else
      {
        Feed = null;
        removed.Add(id);
        pages.Remove(row => row.Id == id);
      }
    });
  }

  internal ApiRequest Scoped(ApiRequest request) => request with
  {
    ExpectedSessionEpoch = viewer.NativeSessionEpoch,
    Headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["X-Expected-Viewer-Id"] = viewer.Identity!.Id },
  };

  private async Task RunAsync(string? id, Func<Task> operation)
  {
    if (!Active) return;
    if (id is null)
    {
      if (Loading) return;
      Loading = true;
      LoadError = null;
    }
    else
    {
      if (!pending.Add(id)) return;
      errors.Remove(id);
    }
    try { await operation().ConfigureAwait(true); }
    catch (Exception ex) when (ex is HttpRequestException or JsonException or IOException or InvalidDataException
        or OperationCanceledException or UnauthorizedAccessException)
    {
      if (!Active) return;
      if (id is null) LoadError = UiMessageKey.NativeDotnetCsharpActionFailed;
      else if (PublicId is not null || pages.HasMore || Rows.Any(row => row.Id == id))
        errors[id] = ex is VouchaApiException { IsRelationLimitReached: true }
            ? UiMessageKey.SharedRelationLimitFollow : UiMessageKey.NativeDotnetCsharpActionFailed;
    }
    finally
    {
      if (id is null) Loading = false;
      else pending.Remove(id);
    }
  }
}
