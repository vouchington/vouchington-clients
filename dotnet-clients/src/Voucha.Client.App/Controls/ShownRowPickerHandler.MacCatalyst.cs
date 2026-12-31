#if MACCATALYST
using Foundation;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using UIKit;

namespace Voucha.Client.App.Controls;

/// <summary>Makes Done save the row the wheel shows.</summary>
/// <remarks>
/// MAUI's Done saves PickerSource.SelectedIndex, which changes only when UIKit calls Selected.
/// UIKit can stop the wheel on a new row without that call, and Done then keeps the old value.
/// </remarks>
public sealed class ShownRowPickerHandler : PickerHandler
{
  private static readonly TimeSpan ReadInterval = TimeSpan.FromMilliseconds(100);
  private NSTimer? reads;

  protected override void ConnectHandler(MauiPicker platformView)
  {
    base.ConnectHandler(platformView);
    platformView.EditingDidBegin += OnEditingBegan;
    platformView.EditingDidEnd += OnEditingEnded;
  }

  protected override void DisconnectHandler(MauiPicker platformView)
  {
    platformView.EditingDidBegin -= OnEditingBegan;
    platformView.EditingDidEnd -= OnEditingEnded;
    StopReading();
    base.DisconnectHandler(platformView);
  }

  /// <summary>Finds the wheel in the action sheet that MAUI presents for this field.</summary>
  internal static UIPickerView? PresentedWheel(UITextField field, IElementHandler? handler)
  {
    var controller = field.Window?.RootViewController;
    while (controller?.PresentedViewController is { } presented) controller = presented;
    return controller is UIAlertController alert
        ? alert.View?.Subviews.OfType<UIPickerView>().FirstOrDefault(
            wheel => wheel.Model is PickerSource source && ReferenceEquals(source.Handler, handler))
        : null;
  }

  internal static IEnumerable<UIScrollView> ScrollViews(UIView view)
  {
    foreach (var child in view.Subviews)
    {
      if (child is UIScrollView scroll) yield return scroll;
      foreach (var nested in ScrollViews(child)) yield return nested;
    }
  }

  // Without a scroll view the motion is unknown, so leave the selection to UIKit.
  private static bool IsResting(UIPickerView wheel)
  {
    var scrolls = ScrollViews(wheel).ToList();
    return scrolls.Count > 0 && !scrolls.Any(scroll => scroll.Tracking || scroll.Dragging || scroll.Decelerating);
  }

  private void OnEditingBegan(object? sender, EventArgs args)
  {
    if (sender is not UITextField field) return;
    // MAUI queues the action sheet from this same event, so look for it afterwards.
    field.BeginInvokeOnMainThread(() =>
    {
      StopReading();
      if (field.IsFirstResponder && PresentedWheel(field, this) is { } wheel) StartReading(wheel);
    });
  }

  private void OnEditingEnded(object? sender, EventArgs args) => StopReading();

  // The default run loop mode pauses this timer while the wheel is being dragged.
  private void StartReading(UIPickerView wheel)
  {
    var row = new ShownWheelRow();
    // Read the opening row now: a drag can start, and pause the timer, before its first read.
    ReportHeldRow(wheel, row);
    var presented = false;
    reads = NSTimer.CreateRepeatingScheduledTimer(ReadInterval, timer =>
    {
      if (wheel.Window is null)
      {
        if (presented) timer.Invalidate();
        return;
      }
      presented = true;
      ReportHeldRow(wheel, row);
    });
  }

  private static void ReportHeldRow(UIPickerView wheel, ShownWheelRow row)
  {
    if (wheel.Model is PickerSource source && wheel.NumberOfComponents > 0 &&
        row.Unreported((int)wheel.SelectedRowInComponent(0), source.SelectedIndex, IsResting(wheel)) is { } shown)
      source.Selected(wheel, shown, 0);
  }

  private void StopReading()
  {
    reads?.Invalidate();
    reads = null;
  }
}
#endif
