#if DEBUG && MACCATALYST
using System.Globalization;

namespace Voucha.Client.App.Pages;

public sealed partial class NotificationPreferencesView
{
  private string? timezoneWheelMotion;

  // A wheel at rest on a row that PickerSource has not received lost UIKit's selection callback;
  // ShownRowPickerHandler then supplies that row, so a second rest event follows.
  // A wheel still held or slowing down never finished the gesture. The passing row changes many
  // times a second, so it starts a new event only at rest.
  private void RecordTimezoneMotion(CatalystGuiAudit audit, UIKit.UIPickerView wheel, Microsoft.Maui.Handlers.PickerSource source)
  {
    if (wheel.NumberOfComponents == 0) return;
    var scrolls = ScrollViews(wheel).ToList();
    var motion = scrolls.Count == 0 ? "unknown"
        : scrolls.Any(scroll => scroll.Tracking) ? "held"
        : scrolls.Any(scroll => scroll.Decelerating) ? "slowing"
        : scrolls.Any(scroll => scroll.Dragging) ? "dragging"
        : "rest";
    var row = wheel.SelectedRowInComponent(0).ToString(CultureInfo.InvariantCulture);
    var selected = source.SelectedIndex.ToString(CultureInfo.InvariantCulture);
    var state = motion is "rest" or "unknown" ? $"{motion}:{selected}:{row}" : $"{motion}:{selected}";
    if (state == timezoneWheelMotion) return;
    timezoneWheelMotion = state;
    audit.PickerEvent("moderation_email_timezone", "wheel-motion", $"motion={motion} row={row} selected={selected}");
  }

  private static IEnumerable<UIKit.UIScrollView> ScrollViews(UIKit.UIView view)
  {
    foreach (var child in view.Subviews)
    {
      if (child is UIKit.UIScrollView scroll) yield return scroll;
      foreach (var nested in ScrollViews(child)) yield return nested;
    }
  }
}
#endif
