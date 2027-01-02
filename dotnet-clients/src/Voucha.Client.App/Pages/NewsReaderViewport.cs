using System.ComponentModel;
using Voucha.Client.Core.Analytics;
using Voucha.Client.Core.NewsFeeds;

namespace Voucha.Client.App.Pages;

internal static class NewsReaderViewport
{
  internal static ReaderViewport Attach(ContentPage page, CollectionView list, IReaderImpressionAnalytics analytics,
      Func<ReaderContext?> context, Func<VisualElement, VisualElement, bool>? intersects = null)
  {
    HashSet<StoryRelatedArticles> watched = [];
    ReaderViewport? viewport = null;
    viewport = new(page, list, analytics, context, row => (row as NewsFeedItem)?.Id, intersects,
        orderedItems: DisplayedItems);
    list.Unloaded += (_, _) => Clear();
    page.Disappearing += (_, _) => Clear();
    return viewport;

    IEnumerable<NewsFeedItem> DisplayedItems()
    {
      Clear();
      if (list.ItemsSource is not IEnumerable<NewsFeedItem> items) yield break;
      foreach (var item in items)
      {
        yield return item;
        if (item.StoryArticles is not { } story) continue;
        if (watched.Add(story)) story.PropertyChanged += OnStoryChanged;
        if (!story.IsExpanded) continue;
        foreach (var article in story.VisibleItems) yield return article;
      }
    }

    void Clear()
    {
      foreach (var story in watched) story.PropertyChanged -= OnStoryChanged;
      watched.Clear();
    }

    void OnStoryChanged(object? sender, PropertyChangedEventArgs e)
    {
      // Expansion, paging and peer mutations all notify this property.
      if (e.PropertyName == nameof(StoryRelatedArticles.VisibleItems)) viewport?.Rebind();
    }
  }
}
