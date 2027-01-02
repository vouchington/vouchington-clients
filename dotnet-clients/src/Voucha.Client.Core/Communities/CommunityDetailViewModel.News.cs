using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Communities;

public interface ICommunityNewsBookmarks
{
  Task<EntityBookmarksResponse> ReadNewsAsync(string id, long epoch, CancellationToken token);
  Task SetNewsAsync(string id, BookmarkPredicate predicate, bool active, long epoch, CancellationToken token);
}

public sealed partial class ApiCommunitiesService : ICommunityNewsBookmarks
{
  public Task<EntityBookmarksResponse> ReadNewsAsync(string id, long epoch, CancellationToken token) =>
      client.SendAsync<EntityBookmarksResponse>(
          VouchaApiEndpoints.EntityBookmarks("community", id) with { ExpectedSessionEpoch = epoch }, token);

  public Task SetNewsAsync(string id, BookmarkPredicate predicate, bool active, long epoch, CancellationToken token)
  {
    var request = active
        ? VouchaApiEndpoints.Bookmark("community", id, predicate.ToApiName())
        : VouchaApiEndpoints.Unbookmark("community", id, predicate.ToApiName());
    return client.SendAsync(request with { ExpectedSessionEpoch = epoch }, token);
  }
}

public sealed partial class CommunityDetailViewModel
{
  private sealed record NewsBookmark(string Id, (string? AccountId, long Epoch) Member, BookmarkPredicate Predicate, bool Active);
  private NewsBookmark? newsBookmark;
  private TaskCompletionSource? newsWrite;

  private NewsBookmark? CurrentNews => newsBookmark is { } bookmark && HasViewerDetail &&
      sessionStore?.Current.MemberBinding == bookmark.Member && Community?.Id == bookmark.Id &&
      !HasActiveBan && !IsArchived && NewsPredicate == bookmark.Predicate ? bookmark : null;

  private BookmarkPredicate? NewsPredicate => Community?.ListType switch
  {
    "follow" => BookmarkPredicate.ProxyFollow,
    "mute" => BookmarkPredicate.ProxyMute,
    _ => null,
  };

  public bool CanChangeNews => !IsLoading && newsWrite is null && CurrentNews is not null;

  public string? NewsAction => CurrentNews is { } bookmark ? localization.Localize((bookmark.Predicate, bookmark.Active) switch
  {
    (BookmarkPredicate.ProxyFollow, false) => UiMessageKey.ExtractedCommunitiesCommunityProxyBookmarkButtonVirtuallyFollow724e5f77,
    (BookmarkPredicate.ProxyFollow, true) => UiMessageKey.ExtractedCommunitiesCommunityProxyBookmarkButtonVirtuallyFollowing1b649994,
    (_, false) => UiMessageKey.ExtractedCommunitiesCommunityProxyBookmarkButtonVirtuallyMute430f0cea,
    (_, true) => UiMessageKey.ExtractedCommunitiesCommunityProxyBookmarkButtonVirtuallyMutingE4a9fdad,
  }) : null;

  private async Task ReadNewsAsync(int revision, CancellationToken token)
  {
    if (service is not ICommunityNewsBookmarks bookmarks || !HasViewerDetail || HasActiveBan || IsArchived ||
        sessionStore?.Current.MemberBinding is not { AccountId: not null } member ||
        Community?.Id is not { } id || NewsPredicate is not { } predicate) return;
    try
    {
      if (newsWrite is { } pending)
      {
        await pending.Task.WaitAsync(token).ConfigureAwait(true);
        if (revision != communityLoadRevision || sessionStore.Current.MemberBinding != member) return;
      }
      var response = await bookmarks.ReadNewsAsync(id, member.Epoch, token).ConfigureAwait(true);
      if (revision == communityLoadRevision && response.Bookmarks is { } state)
        newsBookmark = new(id, member, predicate, state.IsActive(predicate));
    }
    catch (Exception error) when (error is VouchaApiException or VouchaApiDecodeException or HttpRequestException
        or OperationCanceledException or UnauthorizedAccessException)
    {
      // A missing or inaccessible bookmark must not be presented as an invitation to follow.
    }
  }

  public async Task<bool> ToggleNewsAsync(CancellationToken token = default)
  {
    if (!CanChangeNews || CurrentNews is not { } bookmark || service is not ICommunityNewsBookmarks bookmarks) return false;
    var completion = newsWrite = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    OnPropertyChanged(nameof(CanChangeNews));
    try
    {
      await bookmarks.SetNewsAsync(bookmark.Id, bookmark.Predicate, !bookmark.Active, bookmark.Member.Epoch, token).ConfigureAwait(true);
      if (!ReferenceEquals(CurrentNews, bookmark)) return false;
      newsBookmark = bookmark with { Active = !bookmark.Active };
      return true;
    }
    catch (Exception error) when (error is VouchaApiException or VouchaApiDecodeException or HttpRequestException
        or OperationCanceledException or UnauthorizedAccessException)
    {
      if (ReferenceEquals(CurrentNews, bookmark))
      {
        newsBookmark = null;
        ErrorMessage = localization.Localize(UiMessageKey.ExtractedMyFediverseFollowingSaveFailed);
      }
      return false;
    }
    finally
    {
      newsWrite = null;
      completion.TrySetResult();
      OnPropertyChanged(nameof(NewsAction));
      OnPropertyChanged(nameof(CanChangeNews));
    }
  }
}
