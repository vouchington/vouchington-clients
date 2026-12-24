namespace Voucha.Client.Core.Topics;

public sealed partial class TopicExperiencesViewModel
{
  public bool IsSummaryLoading { get; private set; }
  public string? SummaryErrorMessage { get; private set; }
  public bool HasSummaryError => SummaryErrorMessage is not null;
  public IReadOnlyList<TopicExperienceCount> Counts { get; private set; } = [];
  public bool HasSummary => Counts.Count > 0;

  public bool IsLoading { get; private set; }
  public bool HasLoadedList { get; private set; }
  public bool HasMore { get; private set; }
  public string? ErrorMessage { get; private set; }
  public bool HasError => ErrorMessage is not null;

  /// <summary>The pagination control: the next page, or the retry after any failed page.</summary>
  public bool CanContinue => HasError || HasMore;

  public bool IsLoadingFirstPage => IsLoading && !HasRows;

  /// <summary>An empty list is only empty once the server reports no more pages.</summary>
  public bool ShowsEmptyState => HasLoadedList && !HasMore && !HasRows && !HasError;

  public IReadOnlyList<TopicExperienceRow> Rows { get; private set; } = [];
  public bool HasRows => Rows.Count > 0;
  public IReadOnlyList<TopicExperienceDot> Dots { get; private set; } = [];
  public bool HasDots => Dots.Count > 0;
  public double TimelineHeight { get; private set; }
  public string? EarliestDate { get; private set; }

  /// <summary>Null when every date is the same day.</summary>
  public string? LatestDate { get; private set; }

  public IReadOnlyList<TopicExperienceRow> Undated { get; private set; } = [];
  public bool HasUndated => Undated.Count > 0;
  public IReadOnlyList<TopicExperienceLegendEntry> Legend { get; private set; } = [];

  private void NotifySummaryChanged()
  {
    Counts = TopicExperiencePresentation.Counts(summary, localization);
    foreach (var name in new[]
    {
      nameof(IsSummaryLoading), nameof(SummaryErrorMessage), nameof(HasSummaryError), nameof(Counts), nameof(HasSummary),
    })
      OnPropertyChanged(name);
  }

  private void NotifyListChanged()
  {
    Rows = reports.Select(report => TopicExperiencePresentation.Row(report, localization)).ToArray();
    var timeline = TopicExperiencePresentation.Timeline(reports);
    Dots = timeline
        .Select(point => new TopicExperienceDot(
            point.Position / 100, point.Lane * TopicExperiencePresentation.DotSize, Rows[point.Index]))
        .ToArray();
    var lanes = timeline.Count == 0 ? 0 : timeline.Max(point => point.Lane) + 1;
    TimelineHeight = lanes * TopicExperiencePresentation.DotSize + 4;
    EarliestDate = Dots.Count > 0 ? Dots[0].Row.Date : null;
    LatestDate = Dots.Count > 0 && Dots[^1].X > Dots[0].X ? Dots[^1].Row.Date : null;
    Undated = Rows.Where((_, index) => reports[index].Facts?.OccurredOn is null).ToArray();
    Legend = reports.Select(report => report.Facts?.Outcome).Distinct()
        .Select(outcome => TopicExperiencePresentation.Legend(outcome, localization))
        .ToArray();
    foreach (var name in new[]
    {
      nameof(IsLoading), nameof(HasLoadedList), nameof(HasMore), nameof(ErrorMessage), nameof(HasError), nameof(CanContinue),
      nameof(IsLoadingFirstPage), nameof(ShowsEmptyState), nameof(Rows), nameof(HasRows), nameof(Dots), nameof(HasDots),
      nameof(TimelineHeight), nameof(EarliestDate), nameof(LatestDate), nameof(Undated), nameof(HasUndated), nameof(Legend),
    })
      OnPropertyChanged(name);
  }
}
