using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Posts;

public enum ExperienceInputKind { Text, Count, Amount, Choice }
public sealed record ExperienceOption(string Value, UiMessageKey Label);
public sealed record ExperienceField(string Key, UiMessageKey Label,
    ExperienceInputKind Kind = ExperienceInputKind.Text, IReadOnlyList<ExperienceOption>? Choices = null);

public sealed partial class ExperienceFields
{
  public IEnumerable<ExperienceField> Inputs()
  {
    yield return new("occurred_precision", UiMessageKey.SharedExperienceTemplateFormDatePrecision, ExperienceInputKind.Choice,
        [new("day", UiMessageKey.SharedExperienceTemplateFormDay), new("month", UiMessageKey.SharedExperienceTemplateFormMonth)]);
    if (Template.Length == 0)
    {
      yield return new("outcome_text", UiMessageKey.SharedExperienceTemplateFormOutcomeText);
      yield break;
    }
    if (!ExperienceTemplateTexts.Templates.TryGetValue(Template, out var template)) yield break;
    yield return new("attempt", UiMessageKey.SharedExperienceTemplateFormAttempt, ExperienceInputKind.Choice,
        Named(template.Attempts.Keys));
    yield return new("result", UiMessageKey.SharedExperienceTemplateFormOutcome, ExperienceInputKind.Choice,
        Named(template.Attempts.GetValueOrDefault(Get("attempt")) ?? []));
    if (IsFinancial)
      foreach (var field in FinancialFields()) yield return field;
  }

  private static ExperienceOption[] Named(IEnumerable<string> values) =>
      values.Select(value => new ExperienceOption(value, ExperienceTemplateTexts.Names[value])).ToArray();

  private static readonly ExperienceOption[] YesNo =
      [new("true", UiMessageKey.SharedExperienceTemplateFormYes), new("false", UiMessageKey.SharedExperienceTemplateFormNo)];

  private IEnumerable<ExperienceField> FinancialFields()
  {
    yield return new("credit_score_range", UiMessageKey.SharedExperienceTemplateCreditScoreRangeLabel, ExperienceInputKind.Choice,
    [
      new("300-579", UiMessageKey.SharedExperienceTemplateCreditScoreRangeRange300579),
      new("580-669", UiMessageKey.SharedExperienceTemplateCreditScoreRangeRange580669),
      new("670-739", UiMessageKey.SharedExperienceTemplateCreditScoreRangeRange670739),
      new("740-799", UiMessageKey.SharedExperienceTemplateCreditScoreRangeRange740799),
      new("800-850", UiMessageKey.SharedExperienceTemplateCreditScoreRangeRange800850),
    ]);
    yield return new("minimum", UiMessageKey.SharedExperienceTemplateFormMinimum, ExperienceInputKind.Amount);
    yield return new("maximum", UiMessageKey.SharedExperienceTemplateFormMaximum, ExperienceInputKind.Amount);
    yield return new("existing_relationship", UiMessageKey.SharedExperienceTemplateExistingRelationship, ExperienceInputKind.Choice, YesNo);
    if (Template == "credit_card")
    {
      yield return new("credit_limit", UiMessageKey.SharedExperienceTemplateCreditLimit, ExperienceInputKind.Amount);
      yield return new("total_credit_limit_all_cards", UiMessageKey.SharedExperienceTemplateTotalCreditLimitAllCards, ExperienceInputKind.Amount);
      yield return new("application_method", UiMessageKey.SharedExperienceTemplateApplicationMethodLabel, ExperienceInputKind.Choice,
      [
        new("online", UiMessageKey.SharedExperienceTemplateApplicationMethodOnline),
        new("in_branch", UiMessageKey.SharedExperienceTemplateApplicationMethodInBranch),
        new("phone", UiMessageKey.SharedExperienceTemplateApplicationMethodPhone),
        new("pre_approved", UiMessageKey.SharedExperienceTemplateApplicationMethodPreApproved),
      ]);
      yield return new("is_business_application", UiMessageKey.SharedExperienceTemplateIsBusinessApplication, ExperienceInputKind.Choice, YesNo);
      yield return new("hard_inquiries_12m", UiMessageKey.SharedExperienceTemplateHardInquiries12m, ExperienceInputKind.Count);
      yield return new("cards_opened_24m", UiMessageKey.SharedExperienceTemplateCardsOpened24m, ExperienceInputKind.Count);
      yield return new("years_of_credit_history", UiMessageKey.SharedExperienceTemplateYearsOfCreditHistory, ExperienceInputKind.Count);
    }
    else
    {
      yield return new("account_type", UiMessageKey.SharedExperienceTemplateAccountTypeLabel, ExperienceInputKind.Choice,
      [
        new("checking", UiMessageKey.SharedExperienceTemplateAccountTypeChecking),
        new("savings", UiMessageKey.SharedExperienceTemplateAccountTypeSavings),
        new("cd", UiMessageKey.SharedExperienceTemplateAccountTypeCd),
        new("money_market", UiMessageKey.SharedExperienceTemplateAccountTypeMoneyMarket),
      ]);
      yield return new("bonus_amount", UiMessageKey.SharedExperienceTemplateBonusAmount, ExperienceInputKind.Amount);
      yield return new("minimum_balance_requirement", UiMessageKey.SharedExperienceTemplateMinimumBalanceRequirement, ExperienceInputKind.Amount);
      yield return new("direct_deposit_setup", UiMessageKey.SharedExperienceTemplateDirectDepositSetup, ExperienceInputKind.Choice, YesNo);
      yield return new("bonus_requirements", UiMessageKey.SharedExperienceTemplateBonusRequirements);
    }
  }
}
