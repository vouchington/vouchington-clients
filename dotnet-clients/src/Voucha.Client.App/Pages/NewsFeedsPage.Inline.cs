using Voucha.Client.Core.NewsFeeds;
#if WINDOWS
using Microsoft.UI.Xaml.Input;
#endif

namespace Voucha.Client.App.Pages;

public partial class NewsFeedsPage
{
  private bool flushScheduled;

  private void OnReadingScrolled(object? sender, ItemsViewScrolledEventArgs e)
  {
    if (BindingContext is not NewsFeedsPageBinding { InlineReading: true } binding) return;
    foreach (var marker in binding.Markers)
    {
      var (bottom, intentional) = MeasureEnd(marker);
      if (!marker.Crossed(bottom, e.VerticalDelta, FeedItemsView.Height, intentional) ||
          marker.BindingContext is not NewsFeedItem item || !viewModel.QueueInlineRead(item) ||
          flushScheduled) continue;
      flushScheduled = Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(200), FlushReading);
      if (!flushScheduled) FlushReading();
    }
  }

  private void FlushReading()
  {
    flushScheduled = false;
    _ = viewModel.FlushInlineReadsAsync();
  }

  private (double Bottom, bool Intentional) MeasureEnd(NewsArticleLabel marker)
  {
#if MACCATALYST
    if (marker.Handler?.PlatformView is UIKit.UIView { Window: not null } label &&
        FeedItemsView.Handler?.PlatformView is UIKit.UIView container)
    {
      for (var parent = label.Superview; parent is not null; parent = parent.Superview)
      {
        if (parent.Hidden) break;
        if (parent is UIKit.UIScrollView scroll)
        {
          var end = label.ConvertRectToView(label.Bounds, container);
          return (end.Y + end.Height - container.Bounds.Y, scroll.Dragging || scroll.Decelerating);
        }
      }
    }
#elif WINDOWS
    if (marker.Handler?.PlatformView is Microsoft.UI.Xaml.FrameworkElement { IsLoaded: true } element &&
        FeedItemsView.Handler?.PlatformView is Microsoft.UI.Xaml.UIElement container)
    {
      var end = element.TransformToVisual(container).TransformPoint(new Windows.Foundation.Point(0, element.ActualHeight));
      return (end.Y, Environment.TickCount64 < intentDeadline);
    }
#endif
    return (double.NaN, false);
  }

#if WINDOWS
  private long intentDeadline;
  private Microsoft.UI.Xaml.UIElement? readingView;

  private void BindReadingInput(object? sender, EventArgs e)
  {
    readingView?.RemoveHandler(Microsoft.UI.Xaml.UIElement.PointerWheelChangedEvent, new PointerEventHandler(Wheel));
    readingView?.RemoveHandler(Microsoft.UI.Xaml.UIElement.KeyDownEvent, new KeyEventHandler(Key));
    readingView = FeedItemsView.Handler?.PlatformView as Microsoft.UI.Xaml.UIElement;
    readingView?.AddHandler(Microsoft.UI.Xaml.UIElement.PointerWheelChangedEvent, new PointerEventHandler(Wheel), true);
    readingView?.AddHandler(Microsoft.UI.Xaml.UIElement.KeyDownEvent, new KeyEventHandler(Key), true);
  }

  private void Wheel(object sender, PointerRoutedEventArgs e)
  {
    var input = e.GetCurrentPoint(readingView).Properties;
    intentDeadline = !input.IsHorizontalMouseWheel && input.MouseWheelDelta < 0 ? Environment.TickCount64 + 800 : 0;
  }

  private void Key(object sender, KeyRoutedEventArgs e) =>
      intentDeadline = e.Key is Windows.System.VirtualKey.Down or Windows.System.VirtualKey.PageDown ? Environment.TickCount64 + 800 : 0;
#endif
}
