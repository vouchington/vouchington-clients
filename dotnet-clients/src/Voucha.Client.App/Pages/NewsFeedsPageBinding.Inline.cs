namespace Voucha.Client.App.Pages;

public sealed partial class NewsFeedsPageBinding
{
  internal Func<NewsArticleLabel, double>? MeasureBottom { get; init; }
  internal HashSet<NewsArticleLabel> Markers { get; } = [];

  public bool CanReadInline => viewModel.CanReadInline;
  public bool ShowReadingTail => CanReadInline && InlineReading && !HasMore && viewModel.Items.Count > 0;
  public string InlineLabel => viewModel.InlineLabel;
  public bool InlineReading
  {
    get => viewModel.InlineReading;
    set
    {
      if (value == viewModel.InlineReading) return;
      viewModel.InlineReading = value;
      foreach (var marker in Markers.ToArray()) marker.Refresh();
      OnPropertyChanged();
      OnPropertyChanged(nameof(ShowReadingTail));
    }
  }
}
