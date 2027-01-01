using Voucha.Client.App.Controls;
using Voucha.Client.Core.NewsFeeds;

namespace Voucha.Client.App.Pages;

public sealed class NewsArticleBody : ContentView
{
  public static readonly BindableProperty ReaderProperty = BindableProperty.Create(
      nameof(Reader), typeof(NewsFeedsPageBinding), typeof(NewsArticleBody), null,
      propertyChanged: (owner, _, _) => ((NewsArticleBody)owner).Refresh());

  public NewsFeedsPageBinding? Reader
  {
    get => (NewsFeedsPageBinding?)GetValue(ReaderProperty);
    set => SetValue(ReaderProperty, value);
  }

  private NewsFeedsPageBinding? registered;
  private double? previousBottom;

  public NewsArticleBody()
  {
    Loaded += (_, _) => Refresh();
    Unloaded += (_, _) => Detach();
    BindingContextChanged += (_, _) => Refresh();
    SizeChanged += (_, _) => previousBottom = registered?.MeasureBottom?.Invoke(this);
  }

  private void Detach()
  {
    registered?.Markers.Remove(this);
    registered = null;
    previousBottom = null;
  }

  internal void Refresh()
  {
    Detach();
    UpdateBody(BindingContext as NewsFeedItem);
    if (!IsLoaded || Reader is null) return;
    registered = Reader;
    registered.Markers.Add(this);
    previousBottom = registered.MeasureBottom?.Invoke(this);
  }

  // The wrapper stays registered as the end marker. Its bottom follows the last rendered block.
  private void UpdateBody(NewsFeedItem? item)
  {
    if (item is null)
    {
      Content = null;
      return;
    }
    if (Reader?.InlineReading == true && item.IsArticle && !string.IsNullOrWhiteSpace(item.InlineHtml))
    {
      if (Content is not NativeHtmlContentView article || article.Html != item.InlineHtml || article.Fallback != item.ReadingSummary)
        Content = new NativeHtmlContentView { Fallback = item.ReadingSummary, Html = item.InlineHtml };
      return;
    }
    if (Content is not Label compact)
    {
      compact = new Label();
      compact.SetDynamicResource(StyleProperty, "Body");
      Content = compact;
    }
    compact.Text = item.ReadingSummary;
  }

  internal bool Crossed(double bottom, double delta, double height, bool intentional)
  {
    var before = previousBottom;
    previousBottom = bottom;
    return intentional && before is > 0 && before <= height && bottom <= 0 &&
        delta > 0 && delta <= 1.5 * height && Math.Abs(before.Value - bottom - delta) <= 2;
  }
}
