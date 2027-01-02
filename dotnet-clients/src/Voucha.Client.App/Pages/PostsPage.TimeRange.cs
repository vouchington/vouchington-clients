using Voucha.Client.Core.Analytics;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Posts;

namespace Voucha.Client.App.Pages;

public partial class PostsPage
{
  private string? scopedTopicId;
  private FetchPostsRequest? browseScope;

  // The view model clears the filter when the backend flag turns off; mirror it so the page never
  // re-sends (or toggles against) a selection the view model already dropped.
  private void OnViewModelPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
  {
    if (e.PropertyName == nameof(PostsListViewModel.HackerNewsFilter)) hasHackerNewsReferences = viewModel.HackerNewsFilter;
    if (e.PropertyName == nameof(PostsListViewModel.FeedLabels)) SyncFeedPicker();
  }

  public void ConfigureBrowseScope(FetchPostsRequest scope, bool topicScope = false)
  {
    browseScope = scope;
    scopedTopicId = topicScope ? scope.ReviewTopic ?? scope.Topics : null;
    mode = "browse";
    postTypes = scope.PostTypes;
    TimeRangePicker.IsVisible = true;
    FeedButton.IsVisible = !topicScope;
    AllButton.IsVisible = !topicScope;
    ReviewsButton.IsVisible = !topicScope;
    DiscussionsButton.IsVisible = !topicScope;
  }

  /// <summary>Applies a later post route to this already-open page and reloads it.</summary>
  public Task ApplyBrowseScopeAsync(FetchPostsRequest scope)
  {
    ConfigureBrowseScope(scope);
    return LoadCurrentAsync();
  }

  private async void OnTimeRangeSelected(object? sender, string value)
  {
    if (value != viewModel.TimeRange.RequestValue) serviceProvider.RecordFilter(ReaderFilter.PostRange(value));
    await viewModel.SelectBrowseTimeRangeAsync(value).ConfigureAwait(true);
  }
}
