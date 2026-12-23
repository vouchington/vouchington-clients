using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Households;

public sealed record HouseholdMemberRow(
    HouseholdMembership Membership,
    UiText DisplayNameText,
    string? ProtocolRelationship,
    bool CanRemove,
    IUiLocalization Localization)
{
  public string Id => Membership.Id;

  public string LocalizedDisplayName => Localization.Resolve(DisplayNameText);

  public bool IsChangingFinancialAccess { get; init; }

  /// <summary>The server sends null when the setting does not apply to the viewer.</summary>
  public bool ShowsFinancialAccess => Membership.FinancialAccessGranted is not null;

  /// <summary>Only the member changes their own consent; an owner, who can remove members, sees it.</summary>
  public bool ShowsFinancialAccessControl => ShowsFinancialAccess && !CanRemove;

  public bool CanChangeFinancialAccess => !IsChangingFinancialAccess;

  public string LocalizedFinancialAccessStatus => Membership.FinancialAccessGranted is { } granted
      ? Localization.Localize((CanRemove, granted) switch
      {
        (true, true) => UiMessageKey.SettingsHouseholdFinancialAccessMemberAllowed,
        (true, false) => UiMessageKey.SettingsHouseholdFinancialAccessMemberNotAllowed,
        (false, true) => UiMessageKey.SettingsHouseholdFinancialAccessYouAllowed,
        (false, false) => UiMessageKey.SettingsHouseholdFinancialAccessYouNotAllowed,
      })
      : string.Empty;

  public string LocalizedFinancialAccessAction => Localization.Localize(Membership.FinancialAccessGranted == true
      ? UiMessageKey.SettingsHouseholdFinancialAccessRemove
      : UiMessageKey.SettingsHouseholdFinancialAccessAllow);

  public static HouseholdMemberRow FromMembership(
      HouseholdMembership membership,
      bool canRemove,
      IUiLocalization? localization = null)
  {
    ArgumentNullException.ThrowIfNull(membership);
    var username = membership.Individual.Username?.Trim();
    var relationship = membership.Relationship?.Trim();
    return new(
        membership,
        string.IsNullOrEmpty(username)
            ? UiText.Localized(UiMessageKey.NativeSwiftHouseholdsBookmarksHouseholdMember)
            : UiText.UserContent($"@{username}"),
        string.IsNullOrEmpty(relationship) ? null : relationship,
        canRemove,
        localization ?? UiLocalization.English);
  }
}
