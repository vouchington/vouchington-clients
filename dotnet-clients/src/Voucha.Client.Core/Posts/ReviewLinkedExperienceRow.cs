using Voucha.Client.Core.Api;
using Voucha.Client.Core.ExperienceSeries;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Support;

namespace Voucha.Client.Core.Posts;

/// <summary>One linked experience and the series entries listed under it.</summary>
public sealed record ReviewLinkedExperienceRow(
    ExperienceSeriesLinkRow Link,
    IReadOnlyList<ExperienceSeriesLinkRow> Series)
{
  /// <summary>An experience is listed once, whether it is linked or only appears in another's series.</summary>
  public static IReadOnlyList<ReviewLinkedExperienceRow> From(
      IReadOnlyList<ReviewLinkedExperience> experiences,
      IUiLocalization localization)
  {
    ArgumentNullException.ThrowIfNull(experiences);
    var listed = experiences.Select(experience => experience.Id).ToHashSet(StringComparer.Ordinal);
    return experiences.Select(experience => new ReviewLinkedExperienceRow(
        new ExperienceSeriesLinkRow(
            experience.Id,
            $"/experience/{experience.Id}",
            TitleText(experience.Title),
            ExperienceSeriesLinkRow.Direction(null, experience.LinguaRsDetectedLanguage),
            false,
            localization),
        ExperienceSeriesLinkRow.From(
            (experience.SeriesPreview ?? []).Where(member => listed.Add(member.Id)).ToArray(),
            localization,
            untitled: UiMessageKey.ExtractedPostsReviewLinkedExperiencesUntitled))).ToArray();
  }

  internal static UiText TitleText(string? title) =>
      TrimmedText.NonEmpty(title) is { } text
          ? UiText.UserContent(text)
          : UiText.Localized(UiMessageKey.ExtractedPostsReviewLinkedExperiencesUntitled);
}
