using Voucha.Client.Core.Localization;
using Xunit;

namespace Voucha.Client.Core.Tests.Posts;

[CollectionDefinition(nameof(ProcessTimeZoneCollection), DisableParallelization = true)]
public sealed class ProcessTimeZoneCollection;

/// <summary>Changes the process time zone, so it runs on its own.</summary>
[Collection(nameof(ProcessTimeZoneCollection))]
public sealed class ExperienceSummaryTimeZoneTests
{
  [Theory]
  [InlineData("Pacific/Honolulu")]
  [InlineData("Pacific/Kiritimati")]
  public void MonthDoesNotMoveWithTheDeviceTimeZone(string zone)
  {
    var original = Environment.GetEnvironmentVariable("TZ");
    try
    {
      Environment.SetEnvironmentVariable("TZ", zone);
      TimeZoneInfo.ClearCachedData();
      foreach (var date in new[] { "2026-02", "2026-02-01", "2026-02-28" })
      {
        var value = LocalizedCalendarDate.Parse(date, monthOnly: true);
        Assert.Equal("February 2026", UiLocalization.English.Resolve(UiText.CalendarDate(value!.Value)));
      }
    }
    finally
    {
      Environment.SetEnvironmentVariable("TZ", original);
      TimeZoneInfo.ClearCachedData();
    }
  }
}
