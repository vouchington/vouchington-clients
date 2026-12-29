using Voucha.Client.Core.Analytics;
using Voucha.Client.Core.NewsFeeds;

namespace Voucha.Client.App.Pages;

public partial class NewsFeedsPage
{
  private Task ChangeSourceTypeAsync(NewsFeedSourceType type)
  {
    if (viewModel.IsSourceScopeSelected && viewModel.SelectedSourceFeedType != type)
      serviceProvider.RecordFilter(ReaderFilter.SourceType(type));
    return viewModel.SelectSourceFeedTypeAsync(type);
  }

  private async void OnHackerNewsFilterClicked(object? sender, EventArgs e)
  {
    if (!viewModel.IsHackerNewsFilterVisible) return;
    serviceProvider.RecordFilter(ReaderFilter.HackerNews(!viewModel.IsHackerNewsFilterSelected, viewModel.FeedKind));
    await viewModel.ToggleHackerNewsFilterAsync();
  }
}
