using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Topics;

public sealed partial class TopicExperiencesViewModel
{
  public Action<string>? TopicResolved { get; set; }

  private void ReportTopic(string id)
  {
    var report = TopicResolved;
    TopicResolved = null;
    report?.Invoke(id);
  }

  public bool IsSummaryLoading { get; private set; }
  public UiText? SummaryErrorText { get; private set; }
  public string? SummaryErrorMessage => Resolve(SummaryErrorText);
  public bool HasSummaryError => SummaryErrorText is not null;
  public IReadOnlyList<TopicExperienceCount> Counts { get; private set; } = [];
  public bool HasSummary => Counts.Count > 0;

  public bool IsLoading { get; private set; }
  public bool HasLoadedList { get; private set; }
  public bool HasMore { get; private set; }
  public UiText? ErrorText { get; private set; }
  public string? ErrorMessage => Resolve(ErrorText);
  public bool HasError => ErrorText is not null;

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
  public UiText? EarliestDateText { get; private set; }
  public string? EarliestDate => Resolve(EarliestDateText);

  /// <summary>Null when every date is the same day.</summary>
  public UiText? LatestDateText { get; private set; }

  public string? LatestDate => Resolve(LatestDateText);

  public IReadOnlyList<TopicExperienceRow> Undated { get; private set; } = [];
  public bool HasUndated => Undated.Count > 0;
  public IReadOnlyList<TopicExperienceLegendEntry> Legend { get; private set; } = [];

  private string? Resolve(UiText? text) => text is { } value ? localization.Resolve(value) : null;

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
    EarliestDateText = Dots.Count > 0 ? Dots[0].Row.DateText : null;
    LatestDateText = Dots.Count > 0 && Dots[^1].X > Dots[0].X ? Dots[^1].Row.DateText : null;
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
