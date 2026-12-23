namespace Voucha.Client.Core.Localization;

public sealed partial class UiLocalization
{
  public string Resolve(UiText text) =>
      text.Parts is { } parts
          ? string.Join(text.VerbatimValue, parts.Select(Resolve))
          : text.Key is UiMessageKey key
          ? text.Arguments is { Count: > 0 }
              ? Format(key, [.. text.Arguments])
              : Localize(key)
          : text.CalendarValue is { } date
          ? date.ToString(null, localeController.Culture)
          : text.NumberValue is decimal number
              ? FormatNumber(number)
              : text.VerbatimValue ?? string.Empty;
}
