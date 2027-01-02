using Voucha.Client.Core.Analytics;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Posts;

namespace Voucha.Client.App.Pages;

public partial class PostsPage
{
  private Task LoadCurrentAsync()
  {
    var browses = mode == "browse" || !sessionStore.Current.IsAuthenticated;
    viewModel.UseAccount(sessionStore.Current.Identity?.Id);
    TimeRangePicker.IsVisible = browses;
    UpdateFeedHeader(!browses);
    return browses
          ? viewModel.LoadBrowseAsync(postTypes, viewModel.TimeRange.RequestValue, hasHackerNewsReferences: hasHackerNewsReferences, scope: browseScope)
          : viewModel.LoadFeedAsync(feed.FeedType, postTypes, PostTimeRanges.LastWeek);
  }

  private PostFeed feed = PostFeed.Following;
  private bool syncingFeedPicker;

  /// <summary>Selects the feed a link names, before the page first loads.</summary>
  public void ConfigureFeed(PostFeed selected)
  {
    browseScope = null;
    scopedTopicId = null;
    mode = "feed";
    feed = selected;
    postTypes = null;
    hasHackerNewsReferences = null;
    FeedButton.IsVisible = AllButton.IsVisible = ReviewsButton.IsVisible = DiscussionsButton.IsVisible = true;
    TimeRangePicker.IsVisible = false;
    SyncFeedPicker();
  }

  /// <summary>Switches this already-open page to a personal feed and clears browse filters.</summary>
  public Task ApplyFeedModeAsync(PostFeed selected)
  {
    ConfigureFeed(selected);
    return LoadCurrentAsync();
  }

  private void SyncFeedPicker()
  {
    syncingFeedPicker = true;
    FeedPicker.ItemsSource = viewModel.FeedLabels.ToList();
    FeedPicker.SelectedIndex = PostFeed.All.TakeWhile(option => option != feed).Count();
    syncingFeedPicker = false;
  }

  /// <summary>Shows the switcher on the personal feed, and the Communities title on that feed.</summary>
  private void UpdateFeedHeader(bool showsFeed)
  {
    FeedPicker.IsVisible = showsFeed;
    var communities = showsFeed && feed == PostFeed.Communities;
    CommunitiesHeader.IsVisible = communities;
    SetDynamicResource(TitleProperty, (communities
        ? UiMessageKey.NativeDotnetCsharpCommunitiesCommunityPosts
        : UiMessageKey.NativeSwiftPostsListPosts).Value);
  }

  private async void OnFeedPickerChanged(object? sender, EventArgs e)
  {
    if (syncingFeedPicker || FeedPicker.SelectedIndex < 0) return;
    var selected = PostFeed.All[FeedPicker.SelectedIndex];
    if (selected == feed) return;
    serviceProvider.RecordFilter(ReaderFilter.PostFeed(selected.FeedType));
    feed = selected;
    await LoadCurrentAsync();
  }

  private async void OnBrowseCommunitiesClicked(object? sender, EventArgs e)
  {
    if (Shell.Current is AppShell shell) await shell.OpenNativePathAsync("/communities").ConfigureAwait(true);
  }
}
