namespace Voucha.Client.Core.NewsFeeds;

public sealed partial class NewsFeedsViewModel
{
  private bool viewerBound;
  private string? viewerId;
  private NewsFeedScope? awaitingSignIn;

  /// <summary>The switcher's options in the current language.</summary>
  public IReadOnlyList<string> ItemFeedLabels => NewsItemFeed.For(feedKind).Select(feed => localization.Localize(feed.LabelKey)).ToArray();

  public string EmptyFeedDescription => localization.Localize(SelectedScope == NewsFeedScope.CommunitiesFeed
      ? Localization.UiMessageKey.SharedFeedEmptyFollowCommunities
      : Localization.UiMessageKey.NativeDotnetNewsFeedsEmptyDescription);

  public bool IsItemFeedPickerVisible => SelectedScope.GetItemFeed() is not null;

  /// <summary>The open split's position in the switcher, or -1 away from the item feed.</summary>
  public int SelectedItemFeedIndex =>
      SelectedScope.GetItemFeed() is { } feed ? NewsItemFeed.For(feedKind).TakeWhile(option => option != feed).Count() : -1;

  public Task SelectItemFeedAsync(NewsItemFeed feed, CancellationToken cancellationToken = default) =>
      SelectScopeAsync(feedKind.GetItemFeedScope(feed), cancellationToken);

  /// <summary>Selects a scope without loading it.</summary>
  public void RequestScope(NewsFeedScope scope)
  {
    awaitingSignIn = null;
    SelectedScope = scope;
  }

  /// <summary>
  /// Call before loading. Drops what an earlier account saw, and shows the public feed while signed
  /// out, returning to the requested item feed once someone signs in.
  /// </summary>
  public void UseViewer(string? accountId)
  {
    if (viewerBound && !string.Equals(viewerId, accountId, StringComparison.Ordinal))
    {
      (newsFeedService as INewsFeedSessionState)?.ResetSessionState();
      ClearRows();
      IsUnreadOnly = false;
      OnPropertyChanged(nameof(IsUnreadOnly));
    }
    viewerBound = true;
    viewerId = accountId;
    OnPropertyChanged(nameof(CanFilterUnread));

    if (accountId is null && SelectedScope.GetItemFeed() is not null)
    {
      awaitingSignIn = SelectedScope;
      SelectedScope = SelectedScope.GetSignedOutScope();
    }
    else if (accountId is not null && awaitingSignIn is { } waiting)
    {
      awaitingSignIn = null;
      SelectedScope = waiting;
    }
  }

  private void ClearRows()
  {
    Interlocked.Increment(ref loadRequestId);
    feedPages.Reset();
    Items = [];
    ErrorMessage = null;
    IsLoading = false;
    NotifyPaginationChanged();
  }
}
