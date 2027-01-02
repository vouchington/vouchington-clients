using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Pagination;
using Voucha.Client.Core.Support;

namespace Voucha.Client.Core.Posts;

public sealed partial class PostsListViewModel
{
  private readonly EmptyPageContinuation emptyPages = new();
  private readonly HashSet<string> requestedCursors = new(StringComparer.Ordinal);
  private bool accountBound;
  private string? accountId;

  /// <summary>The switcher's options in the current language.</summary>
  public IReadOnlyList<string> FeedLabels => PostFeed.All.Select(feed => localization.Localize(feed.LabelKey)).ToArray();

  /// <summary>False once the list followed the empty-page cap; the manual control still continues.</summary>
  public bool CanAutomaticallyLoadMore => HasMore && !emptyPages.NeedsManualContinuation(HasMore);

  /// <summary>An empty list is only empty once the server reports no more pages.</summary>
  public bool ShowsEmptyState => State == LoadState.Loaded && !HasMore && !HasItems;

  public bool IsCommunitiesFeed => !browsing && activeFeedType == PostFeed.Communities.FeedType;

  /// <summary>Drops everything held for an earlier account, including its in-flight requests.</summary>
  public void UseAccount(string? id)
  {
    if (accountBound && !string.Equals(accountId, id, StringComparison.Ordinal))
    {
      NextRequestId();
      ClearList();
      State = LoadState.Idle;
    }
    accountBound = true;
    accountId = id;
  }

  public async Task LoadFeedAsync(
      string feedType = "any",
      string? postTypes = null,
      string? timeRange = PostTimeRanges.LastWeek,
      CancellationToken cancellationToken = default)
  {
    timeRange ??= PostTimeRanges.LastWeek;
    // Another feed never shows the rows, cursor or error of the one before it.
    if (browsing || !string.Equals(activeFeedType, feedType, StringComparison.Ordinal)) ClearList();
    activeFeedType = feedType;
    activePostTypes = postTypes;
    activeTimeRange = timeRange;
    HackerNewsFilter = null;
    SetProperty(ref browsing, false, nameof(IsHackerNewsFilterVisible));
    endCursor = null;
    HasMore = true;
    var currentRequest = BeginLoad(NextRequestId());
    await RunPagesAsync(
        currentRequest,
        after => postsService.FetchFeedAsync(
            new FetchPostsFeedRequest(feedType, after, PostTypes: postTypes, TimeRange: timeRange), cancellationToken),
        after: null).ConfigureAwait(true);
  }

  private void ClearList()
  {
    Items = [];
    endCursor = null;
    HasMore = false;
    ErrorMessage = null;
    requestedCursors.Clear();
    emptyPages.Restart();
  }

  /// <summary>
  /// Loads one page and follows <c>has_next_page</c> through pages that add no rows, bounded by
  /// <see cref="EmptyPageContinuation.MaxConsecutiveEmptyPages"/>.
  /// </summary>
  private async Task RunPagesAsync(
      int currentRequest,
      Func<string?, Task<PostsFeedResponse>> fetch,
      string? after)
  {
    emptyPages.Restart();
    await ClientLoadAttempt.RunAsync(
        async () =>
        {
          var cursor = after;
          while (true)
          {
            var response = await fetch(cursor).ConfigureAwait(true);
            if (currentRequest != Volatile.Read(ref requestId)) return;
            var previousCount = cursor is null ? 0 : Items.Count;
            ApplyPage(response, cursor);
            emptyPages.Record(Items.Count > previousCount);
            if (!emptyPages.ShouldContinue(HasMore)) break;
            cursor = endCursor;
          }
          State = LoadState.Loaded;
        },
        () => CompleteCanceled(currentRequest),
        message => CompleteError(currentRequest, message)).ConfigureAwait(true);
  }

  public Analytics.ReaderContext? DisplayedList { get; private set; }

  private void ApplyPage(PostsFeedResponse response, string? after)
  {
    var rows = RowsFrom(response);
    if (after is null)
    {
      requestedCursors.Clear();
      var topic = activeBrowseRequest.ReviewTopic ?? activeBrowseRequest.Topics;
      DisplayedList = !browsing
          ? new(new("feed_posts"), (activeFeedType, activePostTypes, activeTimeRange))
          : new(topic is null ? new("posts") : new("topic_posts", topic), activeBrowseRequest);
    }
    else requestedCursors.Add(after);
    Items = after is null
        ? rows
        : PostRow.AppendPage(Items, rows);
    var next = response.PageInfo.EndCursor;
    endCursor = next;
    // A missing or already requested cursor cannot advance, so the list ends there.
    HasMore = response.PageInfo.HasNextPage && !string.IsNullOrEmpty(next) &&
        !string.Equals(next, after, StringComparison.Ordinal) && !requestedCursors.Contains(next);
  }
}
