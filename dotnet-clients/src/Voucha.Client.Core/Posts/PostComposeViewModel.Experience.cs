using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Support;

namespace Voucha.Client.Core.Posts;

public sealed partial class PostComposeViewModel
{
  /// <summary>Free-form, then each template.</summary>
  public IReadOnlyList<string> ExperienceTemplateNames =>
  [
    localization.Localize(UiMessageKey.SharedTopicExperiencesFreeForm),
    .. ExperienceTemplateTexts.Keys.Select(key => localization.Localize(ExperienceTemplateTexts.Templates[key].Title)),
  ];

  public int ExperienceTemplateIndex
  {
    get => ExperienceTemplateTexts.Keys.ToList().IndexOf(ExperienceTemplateKey) + 1;
    set
    {
      // A picker reports -1 while it replaces its items.
      if (value < 0 || value > ExperienceTemplateTexts.Keys.Count) return;
      ExperienceTemplateKey = value == 0 ? "" : ExperienceTemplateTexts.Keys[value - 1];
    }
  }

  public bool CanChooseTemplate => !IsFollowUp;

  /// <summary>Null is free-form. A follow-up keeps the template of the experience it continues.</summary>
  private string? SubmittedExperienceTemplate =>
      followUp is not null ? followUp.TemplateKey : TrimmedText.NonEmpty(ExperienceTemplateKey);

  /// <summary>The web's copy for the named field; anything it does not mark inline reads as the whole form.</summary>
  private string ExperienceFieldMessage(VouchaApiException exception)
  {
    var isRequired = exception.ErrorCode == "STRUCTURED_DATA_FIELD_REQUIRED";
    var key = exception.ErrorField?.Split('.')[0] switch
    {
      "result" when isRequired => UiMessageKey.SharedExperienceFormResultRequired,
      "credit_score_range" when isRequired => UiMessageKey.SharedExperienceFormCreditScoreRangeRequired,
      "topic_ids" when isRequired && SubmittedExperienceTemplate == "credit_card" =>
          UiMessageKey.SharedExperienceFormCardRequired,
      "topic_ids" when isRequired && SubmittedExperienceTemplate == "bank_account" =>
          UiMessageKey.SharedExperienceFormBankAccountRequired,
      "result" or "credit_score_range" or "topic_ids" when !isRequired => UiMessageKey.SharedExperienceFormFieldInvalid,
      _ => UiMessageKey.SharedExperienceFormSubmitInvalid,
    };
    return localization.Localize(key);
  }
}
