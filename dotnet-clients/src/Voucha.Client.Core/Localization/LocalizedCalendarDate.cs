using System.Globalization;
using System.Text.RegularExpressions;

namespace Voucha.Client.Core.Localization;

/// <summary>A day or a month with no time zone, so the device's zone cannot move it to another one.</summary>
internal readonly partial record struct LocalizedCalendarDate(DateOnly Value, bool MonthOnly) : IFormattable
{
  /// <summary>Reads <c>yyyy-MM</c> or <c>yyyy-MM-dd</c>; null for anything else.</summary>
  public static LocalizedCalendarDate? Parse(string? text, bool monthOnly)
  {
    var hasDay = text?.Length == "yyyy-MM-dd".Length;
    return DateOnly.TryParseExact(
        text, hasDay ? "yyyy-MM-dd" : "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out var value)
        ? new LocalizedCalendarDate(value, monthOnly || !hasDay)
        : null;
  }

  public string ToString(string? format, IFormatProvider? formatProvider) =>
      MonthOnly
          ? new LocalizedMonthYear(Value).ToString(format, formatProvider)
          : Value.ToString(
              Weekday().Replace(DateTimeFormatInfo.GetInstance(formatProvider).LongDatePattern, string.Empty),
              formatProvider);

  [GeneratedRegex(@"dddd,?\s*")]
  private static partial Regex Weekday();
}
