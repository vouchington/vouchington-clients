using Voucha.Client.Core.NewsFeeds;
#if WINDOWS
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using WinUI = Microsoft.UI.Xaml;
using WinControls = Microsoft.UI.Xaml.Controls;
using WinPrimitives = Microsoft.UI.Xaml.Controls.Primitives;
#endif

namespace Voucha.Client.App.Pages;

public partial class NewsFeedsPage
{
  private bool flushScheduled;

  private void OnReadingScrolled(object? sender, ItemsViewScrolledEventArgs e)
  {
#if WINDOWS
    var direct = readingGesture.Consume(readingScroll?.VerticalOffset ?? double.NaN, Environment.TickCount64);
#else
    const bool direct = false;
#endif
    if (BindingContext is not NewsFeedsPageBinding { InlineReading: true } binding) return;
    foreach (var marker in binding.Markers)
    {
      var (bottom, intentional) = MeasureEnd(marker);
      if (!marker.Crossed(bottom, e.VerticalDelta, FeedItemsView.Height, intentional || direct) ||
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

  private (double Bottom, bool Intentional) MeasureEnd(NewsArticleBody marker)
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
    if (marker.Handler?.PlatformView is WinUI.FrameworkElement { IsLoaded: true } element &&
        FeedItemsView.Handler?.PlatformView is WinUI.UIElement container)
    {
      var end = element.TransformToVisual(container).TransformPoint(new Windows.Foundation.Point(0, element.ActualHeight));
      return (end.Y, Environment.TickCount64 < intentDeadline);
    }
#endif
    return (double.NaN, false);
  }

#if WINDOWS
  private long intentDeadline;
  private WinUI.FrameworkElement? readingView;
  private WinControls.ScrollViewer? readingScroll;
  private WinPrimitives.ScrollBar? readingBar;
  private readonly WindowsReadingGesture readingGesture = new();

  private void BindReadingInput(object? sender, EventArgs e)
  {
    if (readingView is not null)
    {
      readingView.Loaded -= ReadingLoaded;
      readingView.Unloaded -= ReadingUnloaded;
      readingView.RemoveHandler(WinUI.UIElement.PointerWheelChangedEvent, new PointerEventHandler(Wheel));
      readingView.RemoveHandler(WinUI.UIElement.KeyDownEvent, new KeyEventHandler(Key));
      DetachReadingScroll();
    }
    readingView = FeedItemsView.Handler?.PlatformView as WinUI.FrameworkElement;
    if (readingView is null) return;
    readingView.Loaded += ReadingLoaded;
    readingView.Unloaded += ReadingUnloaded;
    if (readingView.IsLoaded) AttachReadingScroll(readingView);
    readingView.AddHandler(WinUI.UIElement.PointerWheelChangedEvent, new PointerEventHandler(Wheel), true);
    readingView.AddHandler(WinUI.UIElement.KeyDownEvent, new KeyEventHandler(Key), true);
  }

  private void ReadingLoaded(object sender, WinUI.RoutedEventArgs e) => AttachReadingScroll((WinUI.FrameworkElement)sender);

  private void ReadingUnloaded(object sender, WinUI.RoutedEventArgs e) => DetachReadingScroll();

  private void AttachReadingScroll(WinUI.FrameworkElement root)
  {
    DetachReadingScroll();
    readingScroll = FindScrollPart<WinControls.ScrollViewer>(root);
    if (readingScroll is null) return;
    readingScroll.DirectManipulationStarted += PanStarted;
    readingScroll.DirectManipulationCompleted += PanCompleted;
    readingScroll.ApplyTemplate();
    readingBar = FindScrollPart<WinPrimitives.ScrollBar>(readingScroll);
    if (readingBar is not null) readingBar.Scroll += BarScrolled;
  }

  // Search the collection template, never nested controls inside its rows.
  private static T? FindScrollPart<T>(WinUI.DependencyObject root) where T : WinUI.DependencyObject
  {
    if (root is T part && part is not WinPrimitives.ScrollBar { Orientation: WinControls.Orientation.Horizontal }) return part;
    if (root is WinControls.ScrollContentPresenter) return null;
    var count = VisualTreeHelper.GetChildrenCount(root);
    for (var index = 0; index < count; index++)
    {
      var match = FindScrollPart<T>(VisualTreeHelper.GetChild(root, index));
      if (match is not null) return match;
    }
    return null;
  }

  private void DetachReadingScroll()
  {
    if (readingBar is not null) readingBar.Scroll -= BarScrolled;
    if (readingScroll is not null)
    {
      readingScroll.DirectManipulationStarted -= PanStarted;
      readingScroll.DirectManipulationCompleted -= PanCompleted;
    }
    readingBar = null;
    readingScroll = null;
    readingGesture.Reset();
    intentDeadline = 0;
  }

  private void PanStarted(object? sender, object args) => readingGesture.Panning = true;
  private void PanCompleted(object? sender, object args) => readingGesture.Panning = false;

  private void BarScrolled(object sender, WinPrimitives.ScrollEventArgs e)
  {
    if (e.ScrollEventType != WinPrimitives.ScrollEventType.EndScroll)
      readingGesture.TrackBar(e.NewValue, Environment.TickCount64);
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

// ScrollBar.Scroll is user input. A generic offset change can also come from layout or ScrollTo.
internal sealed class WindowsReadingGesture
{
  private double target = double.NaN;
  private long deadline;
  public bool Panning { get; set; }

  public void TrackBar(double offset, long now)
  {
    target = offset;
    deadline = now + 800;
  }

  public bool Consume(double offset, long now)
  {
    var matched = now < deadline && Math.Abs(target - offset) <= 1;
    target = double.NaN;
    return Panning || matched;
  }

  public void Reset()
  {
    Panning = false;
    target = double.NaN;
  }
}
