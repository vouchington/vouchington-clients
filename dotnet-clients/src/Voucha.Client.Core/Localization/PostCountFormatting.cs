namespace Voucha.Client.Core.Localization;

public static class PostCountFormatting
{
  public static string PostCount(this IUiLocalization localization, int count, bool capped, string unit)
  {
    ArgumentNullException.ThrowIfNull(localization);
    if (!capped) return localization.FormatNumber(count);
    var language = localization.Culture.TwoLetterISOLanguageName;
    var compact = count >= 1000 && count % 1000 == 0 && (language != "es" || count >= 10000)
        ? localization.FormatNumber(count / 1000) + (language switch
        {
          "fr" => "\u00a0k",
          "es" or "pt" => "\u00a0mil",
          _ => "K",
        })
        : localization.FormatNumber(count);
    return localization.Format(UiMessageKey.SharedCountLabelFormatted,
        ("count", count), ("unit", unit), ("formattedCount", compact + "+"));
  }
}
