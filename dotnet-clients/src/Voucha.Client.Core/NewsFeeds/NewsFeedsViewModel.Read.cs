using Voucha.Client.Core.Auth;

namespace Voucha.Client.Core.NewsFeeds;

public sealed partial class NewsFeedsViewModel
{
  public bool CanChangeRead(SessionSnapshot viewer) =>
      viewer?.Identity is { SuspendedAt: null } identity && (!viewerBound || viewerId == identity.Id);

  public async Task OpenSourceAsync(NewsFeedItem item, ISessionStore session, Func<Task<bool>> launch)
  {
    ArgumentNullException.ThrowIfNull(item);
    ArgumentNullException.ThrowIfNull(session);
    ArgumentNullException.ThrowIfNull(launch);
    var viewer = session.Current;
    var request = loadRequestId;
    var current = FindArticle(item);
    if (!await launch().ConfigureAwait(true) ||
        current is not { IsArticle: true, IsRead: false, IsHidden: false } ||
        !CanChangeRead(viewer) || viewer.MemberBinding != session.Current.MemberBinding ||
        !CanChangeRead(session.Current) || request != loadRequestId ||
        !ReferenceEquals(current, FindArticle(item))) return;

    await ToggleReadAsync(current).ConfigureAwait(true);
  }

  private NewsFeedItem? FindArticle(NewsFeedItem item) =>
      Items.FirstOrDefault(row => row.FeedRowId == item.FeedRowId && row.Id == item.Id)
      ?? FindStoryPeer(item.Id)?.Items.FirstOrDefault(row => row.Id == item.Id);
}
