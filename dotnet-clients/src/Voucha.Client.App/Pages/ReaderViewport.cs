using Voucha.Client.Core.Analytics;

namespace Voucha.Client.App.Pages;

// CollectionViews recycle and prefetch. A loaded template alone says nothing
// about its visibility. Compare native bounds with the list after layout.
internal sealed class ReaderViewport
{
  private readonly VisualElement list;
  private readonly Func<System.Collections.IEnumerable?> items;
  private readonly ScrollView? outer;
  private readonly IReaderImpressionAnalytics analytics;
  private readonly Func<ReaderContext?> context;
  private readonly Func<object, string?> id;
  private readonly Func<VisualElement, VisualElement, bool> intersects;
  private readonly HashSet<VisualElement> rows = [];
  private readonly Dictionary<object, int> positions = new(ReferenceEqualityComparer.Instance);
  private ReaderContext? displayed;
  private ReaderImpressions? observations;
  private bool active;
  private bool queued;

  internal ReaderViewport(ContentPage page, CollectionView list, IReaderImpressionAnalytics analytics,
      Func<ReaderContext?> context, Func<object, string?> id,
      Func<VisualElement, VisualElement, bool>? intersects = null, ScrollView? outer = null,
      Func<System.Collections.IEnumerable?>? orderedItems = null)
      : this(page, list, orderedItems ?? (() => list.ItemsSource), analytics, context, id, intersects, outer)
  {
    list.Scrolled += (_, _) => Measure();
    list.PropertyChanged += (_, args) =>
    {
      if (args.PropertyName == nameof(CollectionView.ItemsSource)) Rebind();
    };
  }

  internal ReaderViewport(ContentPage page, VisualElement list, Func<System.Collections.IEnumerable?> items,
      IReaderImpressionAnalytics analytics, Func<ReaderContext?> context, Func<object, string?> id,
      Func<VisualElement, VisualElement, bool>? intersects = null, ScrollView? outer = null)
  {
    this.list = list;
    this.items = items;
    this.outer = outer;
    this.analytics = analytics;
    this.context = context;
    this.id = id;
    this.intersects = intersects ?? ReaderIntersection.Visible;
    list.SizeChanged += Schedule;
    if (outer is not null)
    {
      outer.Scrolled += (_, _) => Measure();
      outer.SizeChanged += Schedule;
    }
    page.Appearing += (_, _) => SetActive(true);
    page.Disappearing += (_, _) => SetActive(false);
    list.Unloaded += (_, _) =>
    {
      observations = null;
      displayed = null;
      positions.Clear();
    };
    list.Loaded += (_, _) => Rebind();
  }

  internal void SetActive(bool visible)
  {
    active = visible;
    if (active) Rebind();
  }

  internal void Track(VisualElement row)
  {
    if (!rows.Add(row)) return;
    row.Unloaded += Remove;
    row.SizeChanged += Schedule;
    row.BindingContextChanged += Schedule;
    Schedule(row, EventArgs.Empty);
  }

  private void Remove(object? sender, EventArgs args)
  {
    if (sender is not VisualElement row) return;
    rows.Remove(row);
    row.Unloaded -= Remove;
    row.SizeChanged -= Schedule;
    row.BindingContextChanged -= Schedule;
  }

  internal void Rebind()
  {
    positions.Clear();
    if (!active || items() is not { } source) return;
    var next = context();
    // A refresh can clear the community and rows before the replacement arrives.
    // Keep the seen set but no positions while the list has no displayed context.
    if (next is null) return;
    if (observations is not { IsCurrent: true } || !next.Matches(displayed))
    {
      displayed = next;
      observations = analytics.BeginList(next.List);
    }
    if (observations is null) return;
    var index = 0;
    foreach (object item in source) positions.TryAdd(item, index++);
    Schedule(list, EventArgs.Empty);
  }

  private void Schedule(object? sender, EventArgs args)
  {
    if (queued || !active) return;
    queued = true;
    if (!list.Dispatcher.Dispatch(() =>
    {
      queued = false;
      Measure();
    })) queued = false;
  }

  private static bool IsDisplayed(VisualElement row)
  {
    for (Element? ancestor = row; ancestor is not null; ancestor = ancestor.Parent)
      if (ancestor is VisualElement { IsVisible: false }) return false;
    return true;
  }

  internal void Measure()
  {
    if (!active || observations is not { IsCurrent: true } || !list.IsVisible) return;
    foreach (var row in rows)
    {
      if (IsDisplayed(row) && row.BindingContext is { } item && positions.TryGetValue(item, out var index) &&
          id(item) is { } entityId && intersects(row, list) && (outer is null || intersects(row, outer)))
        observations.Intersect(entityId, index);
    }
  }
}
