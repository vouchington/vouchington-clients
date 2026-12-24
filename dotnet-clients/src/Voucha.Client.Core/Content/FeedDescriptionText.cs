using System.Text.RegularExpressions;

namespace Voucha.Client.Core.Content;

/// <summary>A feed item's <c>data.description</c> as a person should read it.</summary>
public static partial class FeedDescriptionText
{
  /// <summary>
  /// The API sends plain text, which is returned as it is. A server from before that change sends the
  /// feed's own HTML, so text with real markup in it is reduced to its words. Null means nothing to show.
  /// </summary>
  public static string? Plain(string? description)
  {
    var text = description is not null && FeedMarkup().IsMatch(description)
        ? string.Join(' ', NativeHtmlRenderer.Parse(description, imageLabel: string.Empty).Blocks
            .SelectMany(block => block.Inlines)
            .SelectMany(inline => inline.Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)))
        : description?.Trim();
    return string.IsNullOrEmpty(text) ? null : text;
  }

  // A closing tag, a line break, or a link or image tag. A lone <p> or Array<T> is just text.
  [GeneratedRegex(
      @"</(p|div|a|span|strong|em|b|i|ul|ol|li|h[1-6]|blockquote|figure|figcaption|table|code|pre|article|section)\s*>"
          + @"|<br\s*/?>|<(img|a)\s[^<>]*\b(src|href)\s*=",
      RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
      matchTimeoutMilliseconds: 1000)]
  private static partial Regex FeedMarkup();
}
