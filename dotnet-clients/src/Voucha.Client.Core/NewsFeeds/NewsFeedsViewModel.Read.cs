using System.Diagnostics.CodeAnalysis;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Api;

namespace Voucha.Client.Core.NewsFeeds;

public sealed partial class NewsFeedsViewModel
{
  private sealed class CompactRead(bool target)
  {
    // Duplicate deliveries have separate labels, and their value-based hash changes as we update them.
    private readonly Dictionary<NewsReadStatus, bool> previous = new(ReferenceEqualityComparer.Instance);

    public void Show(NewsReadStatus status, NewsReadStatus? source = null)
    {
      previous.TryAdd(status, source is not null && previous.TryGetValue(source, out var original) ? original : status.IsRead);
      status.Confirm(target);
    }

    public void Restore()
    {
      foreach (var (status, original) in previous) status.Confirm(original);
    }
  }

  private sealed class SourceOpen(string itemId)
  {
    public string ItemId { get; } = itemId;
  }

  private readonly List<SourceOpen> sourceOpens = [];
  public IReadOnlySet<string> PendingReadIds => togglingReadIds;

  public bool CanChangeRead(SessionSnapshot viewer) =>
      viewer?.Identity is { SuspendedAt: null } identity && (!viewerBound || viewerId == identity.Id) &&
      (inlineSession is null || (inlineSession.IsCurrent && inlineSession.Viewer.MemberBinding == viewer.MemberBinding));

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

  private string ToggleFailure(Exception failure) => failure is VouchaApiException
      ? NewsReadFailure.From(failure).Message(localization)
      : failure.Message;

  private NewsFeedItem? FindArticle(NewsFeedItem item) =>
      Items.FirstOrDefault(row => row.FeedRowId == item.FeedRowId && row.Id == item.Id)
      ?? FindStoryPeer(item.Id)?.Items.FirstOrDefault(row => row.Id == item.Id);

  [SuppressMessage(
      "Design",
      "CA1031:Do not catch general exception types",
      Justification = "Native news mutations surface API failures in view state before MAUI async event handlers observe them.")]
  private async Task ToggleReadCoreAsync(NewsFeedItem item, long? sessionEpoch, CancellationToken cancellationToken)
  {
    ArgumentNullException.ThrowIfNull(item);
    if (item.Kind is not (NewsFeedItemKind.Article or NewsFeedItemKind.Media)) return;
    var readingSession = inlineSession;
    if (!togglingReadIds.Add(item.Id)) return;

    sourceOpens.RemoveAll(open => open.ItemId == item.Id);
    OnPropertyChanged(nameof(PendingReadIds));

    try
    {
      var previousItems = Items;
      var mutationScope = SelectedScope;
      var mutationLoadRequestId = loadRequestId;
      var isRead = !item.IsRead;
      Task SaveAsync() => sessionEpoch is { } epoch
          ? newsFeedService.SetReadForSessionAsync(item.Id, isRead, epoch, cancellationToken)
          : newsFeedService.SetReadAsync(item.Id, isRead, cancellationToken);
      if (inlineSession is { IsCurrent: true } reading && item.IsArticle && CanChangeRead(reading.Viewer))
      {
        var generation = reading.Generation;
        if (!InlineReading)
        {
          var pending = new CompactRead(isRead);
          reading.Compact.Add(item.Id, pending);
          pending.Show(item.ReadStatus);
          ApplyInlineReceipts();
        }
        ErrorMessage = null;
        try
        {
          await SaveAsync().ConfigureAwait(true);
          if (reading == inlineSession && reading.IsCurrent)
          {
            reading.Compact.Remove(item.Id);
            reading.Failed.Remove(item.Id);
            reading.Receipts[item.Id] = isRead;
            if (!isRead && generation == reading.Generation) reading.Unread.Add(item.Id);
            ApplyInlineReceipts();
          }
        }
        catch (Exception ex)
        {
          if (reading != inlineSession || !reading.IsCurrent) return;
          if (reading.Compact.Remove(item.Id, out var pending))
          {
            pending.Restore();
            ApplyInlineReceipts();
          }
          if (ex is not OperationCanceledException)
            ErrorMessage = NewsReadFailure.From(ex).Message(localization);
        }
        return;
      }
      if (FindStoryPeer(item.Id) is { } related)
      {
        await MutateStoryPeerAsync(related, item, peer => peer with { IsRead = isRead }, false,
            SaveAsync, formatFailure: ToggleFailure).ConfigureAwait(true);
        return;
      }
      Items = ToggleRead(previousItems, item.Id, isRead);
      var optimisticItems = Items;
      ErrorMessage = null;

      try
      {
        await SaveAsync().ConfigureAwait(true);
        if (SelectedScope == mutationScope && loadRequestId == mutationLoadRequestId)
          Items = ToggleRead(Items, item.Id, isRead);
      }
      catch (OperationCanceledException)
      {
        RollbackOptimisticMutation(mutationScope, mutationLoadRequestId, optimisticItems, previousItems, null);
      }
      catch (Exception ex)
      {
        RollbackOptimisticMutation(mutationScope, mutationLoadRequestId, optimisticItems, previousItems, ToggleFailure(ex));
      }
    }
    finally
    {
      if (readingSession == inlineSession && togglingReadIds.Remove(item.Id))
        OnPropertyChanged(nameof(PendingReadIds));
    }
  }
}
