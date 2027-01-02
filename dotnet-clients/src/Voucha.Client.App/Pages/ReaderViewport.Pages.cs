using Voucha.Client.Core.Analytics;
using Voucha.Client.Core.NewsFeeds;
using Voucha.Client.Core.Posts;

namespace Voucha.Client.App.Pages;

public partial class PostsPage
{
  private ReaderViewport? viewport;

  private void AttachReaderViewport()
  {
    if (serviceProvider?.GetService(typeof(IProductSurfaceAnalytics)) is IReaderImpressionAnalytics analytics)
      viewport = new(this, PostsList, analytics, () => viewModel.DisplayedList, row => (row as PostRow)?.Id);
  }

  private void OnReaderRowLoaded(object? sender, EventArgs args)
  {
    if (sender is VisualElement row) viewport?.Track(row);
  }
}

public partial class TopicsPage
{
  private ReaderViewport? viewport;

  private void AttachReaderViewport()
  {
    if (serviceProvider?.GetService(typeof(IProductSurfaceAnalytics)) is IReaderImpressionAnalytics analytics)
      viewport = new(this, TopicsList, analytics, () => viewModel.DisplayedList, row => (row as TopicPageRow)?.Id);
  }

  private void OnReaderRowLoaded(object? sender, EventArgs args)
  {
    if (sender is VisualElement row) viewport?.Track(row);
  }
}

public partial class NewsFeedsPage
{
  private ReaderViewport? viewport;

  private void AttachReaderViewport()
  {
    if (serviceProvider?.GetService(typeof(IProductSurfaceAnalytics)) is IReaderImpressionAnalytics analytics)
      viewport = new(this, FeedItemsView, analytics, () => viewModel.DisplayedList, row => (row as NewsFeedItem)?.Id);
  }

  private void OnReaderRowLoaded(object? sender, EventArgs args)
  {
    if (sender is VisualElement row) viewport?.Track(row);
  }
}
