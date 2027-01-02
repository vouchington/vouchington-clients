using Voucha.Client.Core.Analytics;
using Voucha.Client.Core.NewsFeeds;

namespace Voucha.Client.App.Pages;

public partial class NewsFeedsPage
{
  private bool syncingFeedPicker;

  /// <summary>Selects the scope a link names, before the page first loads.</summary>
  public void ConfigureFeed(NewsFeedScope scope) => viewModel.RequestScope(scope);

  /// <summary>Switches this already-open page to the scope a link names.</summary>
  public Task SelectScopeAsync(NewsFeedScope scope)
  {
    ConfigureFeed(scope);
    return LoadCurrentAsync();
  }

  private Task LoadCurrentAsync()
  {
    viewModel.UseViewer(sessionStore.Current.Identity?.Id);
    return viewModel.LoadAsync();
  }

  private async void OnUnreadOnlyChanged(object? sender, CheckedChangedEventArgs e)
  {
    if (viewModel.IsUnreadOnly == e.Value || !sessionStore.Current.IsAuthenticated) return;
    await viewModel.SetUnreadOnlyAsync(e.Value);
  }

  private void AttachFeedPicker()
  {
    viewModel.PropertyChanged += (_, e) =>
    {
      if (e.PropertyName is nameof(NewsFeedsViewModel.SelectedScope) or nameof(NewsFeedsViewModel.ItemFeedLabels))
        SyncFeedPicker();
    };
    SyncFeedPicker();
  }

  private void SyncFeedPicker()
  {
    syncingFeedPicker = true;
    FeedPicker.IsVisible = viewModel.IsItemFeedPickerVisible;
    FeedPicker.ItemsSource = viewModel.ItemFeedLabels.ToList();
    FeedPicker.SelectedIndex = viewModel.SelectedItemFeedIndex;
    syncingFeedPicker = false;
  }

  private async void OnFeedPickerChanged(object? sender, EventArgs e)
  {
    var index = FeedPicker.SelectedIndex;
    if (syncingFeedPicker || index < 0 || index == viewModel.SelectedItemFeedIndex) return;
    serviceProvider.RecordFilter(ReaderFilter.Feed(viewModel.FeedKind, NewsItemFeed.For(viewModel.FeedKind)[index]));
    await viewModel.SelectItemFeedAsync(NewsItemFeed.For(viewModel.FeedKind)[index]);
  }
}
