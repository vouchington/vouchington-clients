using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Households;

internal static class HouseholdLimitMessage
{
  internal static UiMessageKey? For(VouchaApiException error, bool creating) => error.ErrorCode switch
  {
    "HOUSEHOLD_LIMIT_REACHED" => UiMessageKey.SettingsHouseholdLimitsCreateLimit,
    "HOUSEHOLD_MEMBER_LIMIT_REACHED" => UiMessageKey.SettingsHouseholdLimitsMemberLimit,
    "INDIVIDUAL_HOUSEHOLD_LIMIT_REACHED" => creating
        ? UiMessageKey.SettingsHouseholdLimitsIndividualCreateLimit
        : UiMessageKey.SettingsHouseholdLimitsIndividualJoinLimit,
    _ => null,
  };
}
