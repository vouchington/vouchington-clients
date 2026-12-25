import VouchaAPI
import VouchaLocalization
import VouchaModels

extension NativePostComposeViewModel {
    /// A follow-up keeps the template of the experience it continues, free-form included.
    var submittedExperienceTemplateKey: ExperienceTemplateKey? {
        if let followUp {
            return followUp.templateKey
        }
        return experienceTemplateKey
    }

    func discardExperienceFieldError() {
        experienceFieldError = nil
        experienceFormChangedSincePublish = true
    }

    /// The web's copy for the field the server names; anything it does not mark inline reads as the whole form.
    func experienceFieldMessage(for failure: StructuredDataFieldFailure) -> UiMessageKey {
        let isRequired = failure.code == StructuredDataFieldFailure.requiredCode
        switch failure.field?.split(separator: ".").first {
        case "result":
            return isRequired ? .sharedExperienceFormResultRequired : .sharedExperienceFormFieldInvalid
        case "credit_score_range":
            return isRequired ? .sharedExperienceFormCreditScoreRangeRequired : .sharedExperienceFormFieldInvalid
        case "topic_ids":
            guard isRequired else { return .sharedExperienceFormFieldInvalid }
            return switch submittedExperienceTemplateKey {
            case .creditCard: .sharedExperienceFormCardRequired
            case .bankAccount: .sharedExperienceFormBankAccountRequired
            default: .sharedExperienceFormSubmitInvalid
            }
        default:
            return .sharedExperienceFormSubmitInvalid
        }
    }
}
