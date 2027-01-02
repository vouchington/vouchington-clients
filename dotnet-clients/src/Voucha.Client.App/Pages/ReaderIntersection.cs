namespace Voucha.Client.App.Pages;

internal static class ReaderIntersection
{
  internal static bool Visible(VisualElement row, VisualElement list)
  {
#if MACCATALYST
    if (row.Handler?.PlatformView is UIKit.UIView { Window: not null } view &&
        list.Handler?.PlatformView is UIKit.UIView container && view.Window == container.Window)
    {
      var frame = view.ConvertRectToView(view.Bounds, container);
      var bounds = container.Bounds;
      return Overlaps(frame.X - bounds.X, frame.Y - bounds.Y, frame.Width, frame.Height, bounds.Width, bounds.Height);
    }
#elif WINDOWS
    if (row.Handler?.PlatformView is Microsoft.UI.Xaml.FrameworkElement { IsLoaded: true } view &&
        list.Handler?.PlatformView is Microsoft.UI.Xaml.FrameworkElement { IsLoaded: true } container &&
        view.XamlRoot == container.XamlRoot)
    {
      var origin = view.TransformToVisual(container).TransformPoint(new Windows.Foundation.Point(0, 0));
      return Overlaps(origin.X, origin.Y, view.ActualWidth, view.ActualHeight, container.ActualWidth, container.ActualHeight);
    }
#endif
    return false;
  }

  internal static bool Overlaps(double x, double y, double width, double height, double viewportWidth, double viewportHeight) =>
      width > 0 && height > 0 && viewportWidth > 0 && viewportHeight > 0 &&
      x < viewportWidth && y < viewportHeight && x + width > 0 && y + height > 0;
}
