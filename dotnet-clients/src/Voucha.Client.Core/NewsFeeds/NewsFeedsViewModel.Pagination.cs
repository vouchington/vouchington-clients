using System.Diagnostics.CodeAnalysis;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Pagination;

namespace Voucha.Client.Core.NewsFeeds;

public sealed partial class NewsFeedsViewModel
{
  private readonly CursorPaginationState<NewsFeedItem, string> feedPages = new(item => item.FeedRowId);

  public Analytics.ReaderContext? DisplayedList { get; private set; }
  private VouchaApiClient? readerClient;
  private ReaderPageSettings readerSettings = new();

  public void UseReaderLimits(VouchaApiClient client) => readerClient = client;

  public bool HasMore => feedPages.HasLoadedPage && feedPages.HasMore;

  /// <summary>
  /// False once the feed followed the empty-page cap, so scrolling cannot start another burst; the
  /// manual control still continues.
  /// </summary>
  public bool CanAutomaticallyLoadMore => HasMore && !feedPages.NeedsManualContinuation;
  public bool IsLoadingMore => feedPages.IsLoading && !IsLoading;
  public bool HasPaginationError => !string.IsNullOrWhiteSpace(PaginationErrorMessage);
  public string? PaginationErrorMessage => feedPages.LastError;

  public Task LoadMoreAsync(CancellationToken cancellationToken = default) =>
      LoadFeedPageAsync(replace: false, cancellationToken);

  [SuppressMessage(
      "Design",
      "CA1031:Do not catch general exception types",
      Justification = "The feed UI converts continuation failures into retry state instead of surfacing them from async event handlers.")]
  private async Task LoadFeedPageAsync(
      bool replace,
      CancellationToken cancellationToken,
      Task? hackerNewsConfig = null)
  {
    var requestId = replace ? Interlocked.Increment(ref loadRequestId) : Volatile.Read(ref loadRequestId);
    var scope = SelectedScope;
    var sourceFeedType = SelectedSourceFeedType;
    if (replace) feedPages.Reset();
    else feedPages.ReplaceItems(Items);
    var request = replace ? feedPages.BeginInitialPageIfNeeded() : feedPages.BeginNextPage();
    if (request is null) return;

    if (replace)
    {
      // Only receipts confirmed during this load may override its rows. Keep pending writes and unread suppression.
      inlineSession?.Receipts.Clear();
      IsLoading = true;
      ErrorMessage = null;
    }
    NotifyPaginationChanged();

    var current = request;
    var firstPage = replace;
    bool? hackerNewsReferences = null;
    try
    {
      if (replace)
      {
        var settings = readerClient is not null && !scope.IsSourcesScope()
            ? await ReaderPageSettings.LoadAsync(readerClient, cancellationToken).ConfigureAwait(true)
            : new ReaderPageSettings();
        if (!IsCurrentFeedRequest(requestId, scope, sourceFeedType)) return;
        cancellationToken.ThrowIfCancellationRequested();
        readerSettings = settings;
        feedPages.SetEmptyPageLimit(settings.EmptyPageLimit);
      }
      // Follows has_next_page through pages that add no rows (bounded by EmptyPageContinuation), so an
      // empty or fully filtered page does not strand the feed on its empty state.
      while (true)
      {
        // A requested filter is only sent once the flag is known on; an unfiltered load never waits for it.
        if (firstPage && hackerNewsConfig is not null && hasHackerNewsReferences is not null) await hackerNewsConfig.ConfigureAwait(true);
        if (!IsCurrentFeedRequest(requestId, scope, sourceFeedType)) return;
        // Resolved once so a flag flip mid-continuation cannot pair a filtered cursor with an unfiltered query.
        hackerNewsReferences ??= EffectiveHackerNewsReferences;
        var page = await LoadNewsFeedPageAsync(
            scope,
            sourceFeedType,
            current.Cursor,
            hackerNewsReferences,
            cancellationToken).ConfigureAwait(true);
        if (!IsCurrentFeedRequest(requestId, scope, sourceFeedType) ||
            !feedPages.Complete(current, (firstPage ? page.Items : KeepDisplayedStoryPrimaries(page.Items)).Select(Localized), page.PageInfo.EndCursor, page.PageInfo.HasNextPage)) return;
        if (page.BookmarkBatchLimit is > 0 and var limit) batchLimit = Math.Min(batchLimit, limit);
        if (firstPage)
        {
          var kind = scope.IsSourcesScope() ? "sources" : scope.GetItemFeed() is null ? "news" : "feed_news";
          DisplayedList = new(new(kind), (scope, sourceFeedType, hackerNewsReferences, IsUnreadOnly));
        }
        Items = feedPages.Items;
        ApplyInlineReceipts();
        if (feedPages.ContinueThroughEmptyPage() is not { } next) break;
        current = next;
        firstPage = false;
        NotifyPaginationChanged();
      }
    }
    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
    {
      feedPages.Cancel(current);
      if (replace && requestId == Volatile.Read(ref loadRequestId)) Items = [];
    }
    catch (Exception ex)
    {
      if (!IsCurrentFeedRequest(requestId, scope, sourceFeedType) || !feedPages.Fail(current, ex.Message)) return;
      if (replace)
      {
        Items = [];
        ErrorMessage = ex.Message;
      }
    }
    finally
    {
      if (replace && requestId == Volatile.Read(ref loadRequestId)) IsLoading = false;
      NotifyPaginationChanged();
    }
  }

  private bool IsCurrentFeedRequest(
      int requestId,
      NewsFeedScope scope,
      NewsFeedSourceType sourceFeedType) =>
      requestId == Volatile.Read(ref loadRequestId) &&
      scope == SelectedScope &&
      sourceFeedType == SelectedSourceFeedType;

  private NewsFeedItem Localized(NewsFeedItem item)
  {
    var localized = item with { Localization = localization, IsRead = item.IsRead };
    localized.ReadStatus.SetSaveFailed(item.ReadStatus.SaveFailed);
    if (inlineSession is { IsCurrent: true } reading && reading.Compact.TryGetValue(item.Id, out var pending))
      pending.Show(localized.ReadStatus, item.ReadStatus);
    return localized;
  }

  private void NotifyPaginationChanged()
  {
    OnPropertyChanged(nameof(HasMore));
    OnPropertyChanged(nameof(IsLoadingMore));
    OnPropertyChanged(nameof(PaginationErrorMessage));
    OnPropertyChanged(nameof(HasPaginationError));
  }
}
