using System.Globalization;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Content;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Topics;

public sealed record TopicExperienceCount(string Label, string Count, string Color);

/// <summary>One Experience as the topic list and timeline show it. It names no author, as on the web.</summary>
public sealed record TopicExperienceRow(
    string Id,
    string Title,
    string? TitleFlowDirection,
    string Outcome,
    string Date,
    string Color)
{
  /// <summary>Where the row's post opens.</summary>
  public string Path { get; init; } = string.Empty;

  /// <summary>Title, outcome and date, which names a timeline dot.</summary>
  public string Name { get; init; } = string.Empty;
}

/// <summary><paramref name="X"/> is a fraction of the width; <paramref name="Y"/> is the lane's offset.</summary>
public sealed record TopicExperienceDot(double X, double Y, TopicExperienceRow Row);

public sealed record TopicExperienceLegendEntry(string Label, string Color);

/// <summary>A report as loaded, so its texts can be rebuilt when the language changes.</summary>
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
            Label(entry.Outcome, localization), localization.FormatNumber(entry.Count), Color(entry.Outcome)))
        .ToArray();
  }

  public static TopicExperienceRow Row(TopicExperienceReport report, IUiLocalization localization)
  {
    var (post, facts) = report;
    var titled = !string.IsNullOrEmpty(post.Title);
    var title = titled ? post.Title! : localization.Localize(UiMessageKey.SharedTopicExperiencesUntitled);
    var label = Label(facts?.Outcome, localization);
    var date = Date(facts, localization);
    var language = AuthoredContentLanguage.Resolve(post.DeclaredLanguage, post.LinguaRsDetectedLanguage);
    return new(
        post.Id,
        title,
        titled ? language.Direction?.ToString() : null,
        string.IsNullOrEmpty(facts?.OutcomeText) ? label : facts.OutcomeText,
        date,
        Color(facts?.Outcome))
    {
      Path = $"/experience/{(string.IsNullOrEmpty(post.Slug) ? post.Id : post.Slug)}",
      Name = string.Join(" · ", title, label, date),
    };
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
      new(Label(outcome, localization), Color(outcome));

  private static string Label(string? outcome, IUiLocalization localization) =>
      localization.Localize(outcome is not null && Outcomes.TryGetValue(outcome, out var known)
          ? known.Label
          : UiMessageKey.SharedTopicExperiencesFreeForm);

  private static string Color(string? outcome) =>
      outcome is not null && Outcomes.TryGetValue(outcome, out var known) ? known.Color : OtherColor;

  private static string Date(PostExperienceFacts? facts, IUiLocalization localization) =>
      LocalizedCalendarDate.Parse(facts?.OccurredOn, facts?.OccurredPrecision == "month") is { } date
          ? localization.Resolve(UiText.CalendarDate(date))
          : localization.Localize(UiMessageKey.SharedTopicExperiencesNoDate);

  private static int? Day(string? text) =>
      DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
          ? date.DayNumber
          : null;
}
