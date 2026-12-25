using Voucha.Client.Core.Api;
using Voucha.Client.Core.Content;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Support;

namespace Voucha.Client.Core.ExperienceSeries;

/// <summary>A link to one series member. The current post is listed but not linked.</summary>
public sealed record ExperienceSeriesLinkRow(
    string Id,
    string Path,
    UiText TitleText,
    bool? IsRightToLeft,
    bool IsCurrent,
    IUiLocalization Localization)
{
  public string Title => Localization.Resolve(TitleText);

  public bool IsLink => !IsCurrent;

  public static IReadOnlyList<ExperienceSeriesLinkRow> From(
      IReadOnlyList<ExperienceSeriesMember>? members,
      IUiLocalization localization,
      string? currentPostId = null,
      UiMessageKey? untitled = null) =>
      (members ?? []).Select(member => new ExperienceSeriesLinkRow(
          member.Id,
          member.Path,
          TrimmedText.NonEmpty(member.Title) is { } title
              ? UiText.UserContent(title)
              : UiText.Localized(untitled ?? UiMessageKey.SharedExperienceSeriesUntitled),
          Direction(member.DeclaredLanguage, member.LinguaRsDetectedLanguage),
          member.Id == currentPostId,
          localization)).ToArray();

  internal static bool? Direction(string? declared, string? detected) =>
      AuthoredContentLanguage.Resolve(declared, detected).Direction is { } direction
          ? direction == AuthoredTextDirection.RightToLeft
          : null;
}
