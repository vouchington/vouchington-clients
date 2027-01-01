namespace Voucha.Client.App.Controls;

/// <summary>Finds the row a picker wheel stopped on when UIKit never reported that selection.</summary>
internal sealed class ShownWheelRow
{
  private int? first;
  private int? previous;
  private bool moved;

  /// <summary>Returns the shown row once the wheel has moved since the first read, rests on it for two reads, and it differs from the row Done would save.</summary>
  /// <remarks>A wheel slowing down can show one row for longer than two reads, so an unchanged row is not enough.</remarks>
  public int? Unreported(int shown, int reported, bool resting)
  {
    if (shown < 0) return null;
    first ??= shown;
    moved |= shown != first;
    var held = resting && shown == previous;
    previous = resting ? shown : null;
    return moved && held && shown != reported ? shown : null;
  }
}
