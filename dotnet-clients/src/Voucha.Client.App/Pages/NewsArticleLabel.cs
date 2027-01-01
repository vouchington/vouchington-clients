using Voucha.Client.Core.NewsFeeds;

namespace Voucha.Client.App.Pages;

public sealed class NewsArticleLabel : Label
{
  public static readonly BindableProperty ReaderProperty = BindableProperty.Create(
      nameof(Reader), typeof(NewsFeedsPageBinding), typeof(NewsArticleLabel), null,
      propertyChanged: (owner, _, _) => ((NewsArticleLabel)owner).Refresh());

  public NewsFeedsPageBinding? Reader
  {
    get => (NewsFeedsPageBinding?)GetValue(ReaderProperty);
    set => SetValue(ReaderProperty, value);
  }

  private NewsFeedsPageBinding? registered;
  private double? previousBottom;

  public NewsArticleLabel()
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
    Text = (BindingContext as NewsFeedItem)?.ReadingText(Reader?.InlineReading == true);
    if (!IsLoaded || Reader is null) return;
    registered = Reader;
    registered.Markers.Add(this);
    previousBottom = registered.MeasureBottom?.Invoke(this);
  }

  internal bool Crossed(double bottom, double delta, double height, bool intentional)
  {
    var before = previousBottom;
    previousBottom = bottom;
    return intentional && before is > 0 && before <= height && bottom <= 0 &&
        delta > 0 && delta <= 1.5 * height && Math.Abs(before.Value - bottom - delta) <= 2;
  }
}
