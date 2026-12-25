using System.Globalization;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Content;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Navigation;

namespace Voucha.Client.Core.Topics;

public sealed record TopicExperienceCount(
    UiText LabelText, UiText CountText, string Color, IUiLocalization Localization)
{
  public string Label => Localization.Resolve(LabelText);
  public string Count => Localization.Resolve(CountText);
}

/// <summary>One Experience as the topic list and timeline show it. It names no author, as on the web.</summary>
public sealed record TopicExperienceRow(
    string Id,
    UiText TitleText,
    string? TitleFlowDirection,
    UiText OutcomeLabelText,
    UiText OutcomeText,
    UiText DateText,
    string Color,
    NativeRoutePath TargetPath,
    IUiLocalization Localization)
{
  public string Title => Localization.Resolve(TitleText);

  /// <summary>The reporter's own words for the outcome, else the outcome's name.</summary>
  public string Outcome => Localization.Resolve(OutcomeText);

  public string Date => Localization.Resolve(DateText);

  /// <summary>Title, outcome and date, which names a timeline dot.</summary>
  public UiText NameText => UiText.Joined(" · ", [TitleText, OutcomeLabelText, DateText]);

  public string Name => Localization.Resolve(NameText);
}

/// <summary><paramref name="X"/> is a fraction of the width; <paramref name="Y"/> is the lane's offset.</summary>
public sealed record TopicExperienceDot(double X, double Y, TopicExperienceRow Row);

public sealed record TopicExperienceLegendEntry(UiText LabelText, string Color, IUiLocalization Localization)
{
  public string Label => Localization.Resolve(LabelText);
}

/// <summary>A report as loaded, from which the shown rows are built.</summary>
internal sealed record TopicExperienceReport(Post Post, PostExperienceFacts? Facts);

internal static class TopicExperiencePresentation
{
  public const double DotSize = 28;

  private const string OtherColor = "#6B7280";

  private static readonly Dictionary<string, (UiMessageKey Label, string Color)> Outcomes = new(StringComparer.Ordinal)
  {
    ["approved"] = (UiMessageKey.SharedExperienceTemplateApproved, "#16A34A"),
    ["denied"] = (UiMessageKey.SharedExperienceTemplateDenied, "#DC2626"),
    ["pending"] = (UiMessageKey.SharedExperienceTemplatePending, "#D97706"),
    ["counter_offer"] = (UiMessageKey.SharedExperienceTemplateCounterOffer, "#EA580C"),
    ["retention_offer"] = (UiMessageKey.SharedExperienceTemplateRetentionOffer, "#4F46E5"),
    ["sign_up_bonus"] = (UiMessageKey.SharedExperienceTemplateSignUpBonus, "#9333EA"),
    ["offer"] = (UiMessageKey.SharedExperienceTemplateOffer, "#2563EB"),
    ["waitlisted"] = (UiMessageKey.SharedExperienceTemplateWaitlisted, "#DB2777"),
    ["completed"] = (UiMessageKey.SharedExperienceTemplateCompleted, "#0D9488"),
  };

  /// <summary>Largest first, then by outcome with free-form ahead of a tie, as on the web.</summary>
  public static IReadOnlyList<TopicExperienceCount> Counts(TopicExperienceSummary? summary, IUiLocalization localization)
  {
    if (summary is null) return [];
    var counts = summary.OutcomeCounts.Select(pair => (Outcome: (string?)pair.Key, Count: pair.Value)).ToList();
    if (summary.FreeFormCount > 0) counts.Add((null, summary.FreeFormCount));
    return counts
        .OrderByDescending(entry => entry.Count)
        .ThenBy(entry => entry.Outcome ?? string.Empty, StringComparer.Ordinal)
        .Select(entry => new TopicExperienceCount(
            Label(entry.Outcome), UiText.Number(entry.Count), Color(entry.Outcome), localization))
        .ToArray();
  }

  public static TopicExperienceRow Row(TopicExperienceReport report, IUiLocalization localization)
  {
    var (post, facts) = report;
    var titled = !string.IsNullOrEmpty(post.Title);
    var label = Label(facts?.Outcome);
    var language = AuthoredContentLanguage.Resolve(post.DeclaredLanguage, post.LinguaRsDetectedLanguage);
    return new(
        post.Id,
        titled ? UiText.UserContent(post.Title) : UiText.Localized(UiMessageKey.SharedTopicExperiencesUntitled),
        titled ? language.Direction?.ToString() : null,
        label,
        string.IsNullOrEmpty(facts?.OutcomeText) ? label : UiText.UserContent(facts.OutcomeText),
        Date(facts),
        Color(facts?.Outcome),
        NativeRoutePath.Entity("experience", string.IsNullOrEmpty(post.Slug) ? post.Id : post.Slug),
        localization);
  }

  /// <summary>The web's positions: 5% to 95% by date, in as many lanes as keep the dots 10% apart.</summary>
  public static IReadOnlyList<(int Index, double Position, int Lane)> Timeline(
      IReadOnlyList<TopicExperienceReport> reports)
  {
    var dated = reports
        .Select((report, index) => (Index: index, Day: Day(report.Facts?.OccurredOn)))
        .Where(entry => entry.Day is not null)
        .OrderBy(entry => entry.Day)
        .ToArray();
    if (dated.Length == 0) return [];
    var start = dated[0].Day!.Value;
    var duration = dated[^1].Day!.Value - start;
    var laneEnds = new List<double>();
    return dated.Select(entry =>
    {
      var position = duration > 0 ? 5 + 90d * (entry.Day!.Value - start) / duration : 50;
      var lane = laneEnds.FindIndex(end => position - end >= 10);
      if (lane < 0)
      {
        lane = laneEnds.Count;
        laneEnds.Add(position);
      }
      else
      {
        laneEnds[lane] = position;
      }
      return (entry.Index, position, lane);
    }).ToArray();
  }

  public static TopicExperienceLegendEntry Legend(string? outcome, IUiLocalization localization) =>
      new(Label(outcome), Color(outcome), localization);

  private static UiText Label(string? outcome) =>
      UiText.Localized(outcome is not null && Outcomes.TryGetValue(outcome, out var known)
          ? known.Label
          : UiMessageKey.SharedTopicExperiencesFreeForm);

  private static string Color(string? outcome) =>
      outcome is not null && Outcomes.TryGetValue(outcome, out var known) ? known.Color : OtherColor;

  private static UiText Date(PostExperienceFacts? facts) =>
      LocalizedCalendarDate.Parse(facts?.OccurredOn, facts?.OccurredPrecision == "month") is { } date
          ? UiText.CalendarDate(date)
          : UiText.Localized(UiMessageKey.SharedTopicExperiencesNoDate);

  private static int? Day(string? text) =>
      DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
          ? date.DayNumber
          : null;
}
