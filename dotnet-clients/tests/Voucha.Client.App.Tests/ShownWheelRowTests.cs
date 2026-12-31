using Voucha.Client.App.Controls;
using Xunit;

namespace Voucha.Client.App.Tests;

public sealed class ShownWheelRowTests
{
  // Each case lists the shown row at each read while UIKit has reported only `reported`.
  [Theory]
  [InlineData(new[] { 0, 13, 36, 40, 40 }, 0, 40)] // The wheel stopped on a row nobody reported.
  [InlineData(new[] { 5, 9, 5, 5 }, 9, 5)] // It came back to the first row after reporting another.
  [InlineData(new[] { 0, 13, 36, 40 }, 0, null)] // It is still moving.
  [InlineData(new[] { 0, 40, 40 }, 40, null)] // The row was reported.
  [InlineData(new[] { 0, 0, 0 }, 7, null)] // It has not moved since the sheet opened.
  [InlineData(new[] { 0, -1, -1 }, 0, null)] // It shows no row.
  public void ReturnsOnlyAHeldRowThatWasNotReported(int[] shown, int reported, int? expected)
  {
    var row = new ShownWheelRow();
    foreach (var read in shown[..^1]) Assert.Null(row.Unreported(read, reported, resting: true));

    Assert.Equal(expected, row.Unreported(shown[^1], reported, resting: true));
  }

  [Fact]
  public void WaitsForASlowingWheelToRest()
  {
    var row = new ShownWheelRow();
    Assert.Null(row.Unreported(0, 0, resting: true));

    // The wheel crossed row 95 slowly enough to show it twice, then stopped on 96.
    Assert.Null(row.Unreported(95, 0, resting: false));
    Assert.Null(row.Unreported(95, 0, resting: false));
    Assert.Null(row.Unreported(96, 0, resting: false));
    Assert.Null(row.Unreported(96, 0, resting: true));
    Assert.Equal(96, row.Unreported(96, 0, resting: true));
  }
}
