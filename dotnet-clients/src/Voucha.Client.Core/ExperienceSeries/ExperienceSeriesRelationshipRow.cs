using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.ExperienceSeries;

/// <summary>A followed or subscribed series. It names no author, only its latest readable title.</summary>
public sealed record ExperienceSeriesRelationshipRow(
    ExperienceSeriesRelationship Relationship,
    int Number,
    bool CanRemove,
    IUiLocalization Localization)
{
  public string Id => Relationship.Id;

  public UiText TitleText => Relationship.Title is { } title
      ? UiText.UserContent(title)
      : UiText.Localized(UiMessageKey.SharedExperienceSeriesUnavailable);

  public string Title => Localization.Resolve(TitleText);

  public string NumberLabel => Localization.Resolve(UiText.Number(Number));

  public bool? IsRightToLeft => ExperienceSeriesLinkRow.Direction(
      Relationship.DeclaredLanguage, Relationship.LinguaRsDetectedLanguage);

  public bool IsFollowed => Relationship.FollowedAt is not null;

  public bool IsSubscribed => Relationship.SubscribedAt is not null;

  public string? FollowedSince => Since(Relationship.FollowedAt);

  public string? SubscribedSince => Since(Relationship.SubscribedAt);

  public string UnfollowLabel => Localization.Localize(UiMessageKey.SharedExperienceSeriesUnfollow);

  public string UnsubscribeLabel => Localization.Localize(UiMessageKey.SharedExperienceSeriesUnsubscribe);

  private string? Since(DateTimeOffset? date) =>
      date is { } value ? Localization.FormatDateTime(value, TimeZoneInfo.Local) : null;
}
