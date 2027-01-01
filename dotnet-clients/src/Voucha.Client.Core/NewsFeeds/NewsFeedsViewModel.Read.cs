using Voucha.Client.Core.Auth;

namespace Voucha.Client.Core.NewsFeeds;

public sealed partial class NewsFeedsViewModel
{
  private sealed class SourceOpen(string itemId)
  {
    public string ItemId { get; } = itemId;
  }

  private readonly List<SourceOpen> sourceOpens = [];
  public IReadOnlySet<string> PendingReadIds => togglingReadIds;

  public bool CanChangeRead(SessionSnapshot viewer) =>
      viewer?.Identity is { SuspendedAt: null } identity && (!viewerBound || viewerId == identity.Id);

  public Task ToggleReadAsync(NewsFeedItem item, CancellationToken cancellationToken = default) =>
      ToggleReadCoreAsync(item, null, cancellationToken);

  public Task ToggleReadForViewerAsync(NewsFeedItem item, SessionSnapshot viewer, CancellationToken cancellationToken = default) =>
      CanChangeRead(viewer) ? ToggleReadCoreAsync(item, viewer.NativeSessionEpoch, cancellationToken) : Task.CompletedTask;

  public async Task OpenSourceAsync(NewsFeedItem item, ISessionStore session, Func<Task<bool>> launch)
  {
    ArgumentNullException.ThrowIfNull(item);
    ArgumentNullException.ThrowIfNull(session);
    ArgumentNullException.ThrowIfNull(launch);
    var viewer = session.Current;
    var request = loadRequestId;
    var current = FindArticle(item);
    var pending = new SourceOpen(item.Id);
    sourceOpens.Add(pending);
    try
    {
      if (!await launch().ConfigureAwait(true) || !sourceOpens.Contains(pending) ||
          current is not { IsArticle: true, IsRead: false, IsHidden: false } ||
          !CanChangeRead(viewer) || viewer.MemberBinding != session.Current.MemberBinding ||
          !CanChangeRead(session.Current) || request != loadRequestId ||
          FindArticle(item) is not { IsArticle: true, IsRead: false, IsHidden: false } latest ||
          latest.FeedRowId != current.FeedRowId || latest.Link != current.Link) return;

      await ToggleReadForViewerAsync(latest, viewer).ConfigureAwait(true);
    }
    finally
    {
      sourceOpens.Remove(pending);
    }
  }

  private NewsFeedItem? FindArticle(NewsFeedItem item) =>
      Items.FirstOrDefault(row => row.FeedRowId == item.FeedRowId && row.Id == item.Id)
      ?? FindStoryPeer(item.Id)?.Items.FirstOrDefault(row => row.Id == item.Id);
}
