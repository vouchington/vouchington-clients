using System.Text;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;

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
        ? Words(description)
        : description?.Trim();
    return string.IsNullOrEmpty(text) ? null : text;
  }

  internal static string? FromHtml(string? html) =>
      !string.IsNullOrWhiteSpace(html) && Words(html) is { Length: > 0 } text ? text : null;

  // The text of the parsed HTML, spaced only where the HTML breaks a line, not at each inline element.
  private static string Words(string html)
  {
    var text = new StringBuilder();
    if (new HtmlParser().ParseDocument(html).Body is { } body) Append(body, text);
    return string.Join(' ', text.ToString().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
  }

  private static void Append(INode node, StringBuilder text)
  {
    foreach (var child in node.ChildNodes)
    {
      if (child is IText run) text.Append(run.Data);
      if (child is not IElement element || NativeHtmlRenderer.IsUnsafeElement(element)) continue;
      var breaksLine = BreaksLine(element);
      if (breaksLine) text.Append(' ');
      Append(element, text);
      if (breaksLine) text.Append(' ');
    }
  }

  private static bool BreaksLine(IElement element) =>
      element.LocalName is "address" or "article" or "aside" or "blockquote" or "br" or "caption" or "dd"
          or "details" or "div" or "dl" or "dt" or "figcaption" or "figure" or "footer" or "h1" or "h2" or "h3"
          or "h4" or "h5" or "h6" or "header" or "hr" or "li" or "main" or "nav" or "ol" or "p" or "pre"
          or "section" or "summary" or "table" or "td" or "th" or "tr" or "ul";

  // A closing tag, a line break, or a link or image tag. A lone <p> or Array<T> is just text.
  [GeneratedRegex(
      @"</(p|div|a|span|strong|em|b|i|ul|ol|li|h[1-6]|blockquote|figure|figcaption|table|code|pre|article|section)\s*>"
          + @"|<br\s*/?>|<(img|a)\s[^<>]*\b(src|href)\s*=",
      RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
      matchTimeoutMilliseconds: 1000)]
  private static partial Regex FeedMarkup();
}
