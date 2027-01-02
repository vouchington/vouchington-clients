using Voucha.Client.Core.Analytics;

namespace Voucha.Client.App.Pages;

// CollectionViews recycle and prefetch. A loaded template alone says nothing
// about its visibility. Compare native bounds with the list after layout.
internal sealed class ReaderViewport
{
  private readonly CollectionView list;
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
      Func<VisualElement, VisualElement, bool>? intersects = null)
  {
    this.list = list;
    this.analytics = analytics;
    this.context = context;
    this.id = id;
    this.intersects = intersects ?? ReaderIntersection.Visible;
    list.Scrolled += (_, _) => Measure();
    list.SizeChanged += Schedule;
    list.PropertyChanged += (_, args) =>
    {
      if (args.PropertyName == nameof(CollectionView.ItemsSource)) Rebind();
    };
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
    if (!active || list.ItemsSource is null) return;
    var next = context();
    if (observations is not { IsCurrent: true } || next?.Matches(displayed) != true)
    {
      displayed = next;
      observations = next is null ? null : analytics.BeginList(next.List);
    }
    if (observations is null) return;
    var index = 0;
    foreach (object item in list.ItemsSource) positions.TryAdd(item, index++);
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

  internal void Measure()
  {
    if (!active || observations is not { IsCurrent: true } || !list.IsVisible) return;
    foreach (var row in rows)
    {
      if (row.IsVisible && row.BindingContext is { } item && positions.TryGetValue(item, out var index) &&
          id(item) is { } entityId && intersects(row, list)) observations.Intersect(entityId, index);
    }
  }
}
