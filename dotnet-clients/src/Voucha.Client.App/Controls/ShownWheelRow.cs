namespace Voucha.Client.App.Controls;

/// <summary>Finds the row a picker wheel stopped on when UIKit never reported that selection.</summary>
internal sealed class ShownWheelRow
{
  private int? first;
  private int? previous;
  private bool moved;

  /// <summary>Returns the shown row once it holds for two reads and differs from the row Done would save.</summary>
  public int? Unreported(int shown, int reported)
  {
    if (shown < 0) return null;
    first ??= shown;
    moved |= shown != first;
    var held = shown == previous;
    previous = shown;
    return moved && held && shown != reported ? shown : null;
  }
}
