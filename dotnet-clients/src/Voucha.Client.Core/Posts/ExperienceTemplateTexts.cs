using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Posts;

internal sealed record ExperienceTemplateText(
    UiMessageKey Title,
    IReadOnlyDictionary<string, string[]> Attempts,
    bool HasCreditScoreRange = false);

/// <summary>The templates of the web's <c>ts-shared/experiences</c>: the results each attempt allows, and each name.</summary>
internal static class ExperienceTemplateTexts
{
  /// <summary>The names of attempts and results. <c>sign_up_bonus</c> is both.</summary>
  internal static IReadOnlyDictionary<string, UiMessageKey> Names { get; } = new Dictionary<string, UiMessageKey>
  {
    ["apply"] = UiMessageKey.SharedExperienceTemplateApply,
    ["credit_limit_increase"] = UiMessageKey.SharedExperienceTemplateCreditLimitIncrease,
    ["retention_call"] = UiMessageKey.SharedExperienceTemplateRetentionCall,
    ["sign_up_bonus"] = UiMessageKey.SharedExperienceTemplateSignUpBonus,
    ["join"] = UiMessageKey.SharedExperienceTemplateJoin,
    ["redeem"] = UiMessageKey.SharedExperienceTemplateRedeem,
    ["status_match"] = UiMessageKey.SharedExperienceTemplateStatusMatch,
    ["financial_aid"] = UiMessageKey.SharedExperienceTemplateFinancialAid,
    ["promotion"] = UiMessageKey.SharedExperienceTemplatePromotion,
    ["renew"] = UiMessageKey.SharedExperienceTemplateRenew,
    ["maintenance"] = UiMessageKey.SharedExperienceTemplateMaintenance,
    ["approved"] = UiMessageKey.SharedExperienceTemplateApproved,
    ["denied"] = UiMessageKey.SharedExperienceTemplateDenied,
    ["pending"] = UiMessageKey.SharedExperienceTemplatePending,
    ["counter_offer"] = UiMessageKey.SharedExperienceTemplateCounterOffer,
    ["retention_offer"] = UiMessageKey.SharedExperienceTemplateRetentionOffer,
    ["offer"] = UiMessageKey.SharedExperienceTemplateOffer,
    ["waitlisted"] = UiMessageKey.SharedExperienceTemplateWaitlisted,
    ["completed"] = UiMessageKey.SharedExperienceTemplateCompleted,
  };

  /// <summary>The picker's order.</summary>
  internal static IReadOnlyList<string> Keys { get; } =
  [
    "credit_card", "bank_account", "airline_loyalty", "university", "employer", "citizenship_visa", "property_management",
  ];

  private static readonly string[] Application = ["approved", "denied", "pending"];
  private static readonly string[] Offer = ["offer", "denied", "pending"];

  internal static IReadOnlyDictionary<string, ExperienceTemplateText> Templates { get; } =
      new Dictionary<string, ExperienceTemplateText>
      {
        ["credit_card"] = new(
            UiMessageKey.SharedExperienceTemplateCreditCard,
            new Dictionary<string, string[]>
            {
              ["apply"] = [.. Application, "counter_offer"],
              ["credit_limit_increase"] = Application,
              ["retention_call"] = [.. Offer, "retention_offer"],
              ["sign_up_bonus"] = [.. Offer, "sign_up_bonus"],
            },
            HasCreditScoreRange: true),
        ["bank_account"] = new(
            UiMessageKey.SharedExperienceTemplateBankAccount,
            new Dictionary<string, string[]> { ["apply"] = Application, ["sign_up_bonus"] = [.. Offer, "sign_up_bonus"] },
            HasCreditScoreRange: true),
        ["airline_loyalty"] = new(
            UiMessageKey.SharedExperienceTemplateAirlineLoyalty,
            new Dictionary<string, string[]>
            {
              ["join"] = Application,
              ["redeem"] = Application,
              ["status_match"] = Application,
            }),
        ["university"] = new(
            UiMessageKey.SharedExperienceTemplateUniversity,
            new Dictionary<string, string[]> { ["apply"] = [.. Application, "waitlisted"], ["financial_aid"] = Application }),
        ["employer"] = new(
            UiMessageKey.SharedExperienceTemplateEmployer,
            new Dictionary<string, string[]> { ["apply"] = [.. Application, "offer"], ["promotion"] = Application }),
        ["citizenship_visa"] = new(
            UiMessageKey.SharedExperienceTemplateCitizenshipVisa,
            new Dictionary<string, string[]> { ["apply"] = Application, ["renew"] = Application }),
        ["property_management"] = new(
            UiMessageKey.SharedExperienceTemplatePropertyManagement,
            new Dictionary<string, string[]>
            {
              ["apply"] = Application,
              ["maintenance"] = ["completed", "denied", "pending"],
              ["renew"] = Application,
            }),
      };

  internal static UiText? Name(string? value) =>
      value is not null && Names.TryGetValue(value, out var key) ? UiText.Localized(key) : null;
}
