import VouchaLocalization
import VouchaModels

/// Each template's name and the names of its attempts and results.
package struct ExperienceTemplateText {
    let title: UiMessageKey
    let template: ExperienceTemplateKey

    var attempts: [String: Set<String>] {
        template.attempts
    }

    var hasCreditScoreRange: Bool {
        template.takesFinancialFields
    }

    /// The name of an attempt or a result. `sign_up_bonus` is both.
    package static func name(_ value: String?) -> UiVerbatimText? {
        value.flatMap { names[$0] }.map { .message($0) }
    }

    static let names: [String: UiMessageKey] = [
        "apply": .sharedExperienceTemplateApply,
        "credit_limit_increase": .sharedExperienceTemplateCreditLimitIncrease,
        "retention_call": .sharedExperienceTemplateRetentionCall,
        "sign_up_bonus": .sharedExperienceTemplateSignUpBonus,
        "join": .sharedExperienceTemplateJoin,
        "redeem": .sharedExperienceTemplateRedeem,
        "status_match": .sharedExperienceTemplateStatusMatch,
        "financial_aid": .sharedExperienceTemplateFinancialAid,
        "promotion": .sharedExperienceTemplatePromotion,
        "renew": .sharedExperienceTemplateRenew,
        "maintenance": .sharedExperienceTemplateMaintenance,
        "approved": .sharedExperienceTemplateApproved,
        "denied": .sharedExperienceTemplateDenied,
        "pending": .sharedExperienceTemplatePending,
        "counter_offer": .sharedExperienceTemplateCounterOffer,
        "retention_offer": .sharedExperienceTemplateRetentionOffer,
        "offer": .sharedExperienceTemplateOffer,
        "waitlisted": .sharedExperienceTemplateWaitlisted,
        "completed": .sharedExperienceTemplateCompleted
    ]

    static let templates: [String: Self] = Dictionary(
        uniqueKeysWithValues: ExperienceTemplateKey.allCases.map { key in
            (key.rawValue, Self(title: title(key), template: key))
        }
    )

    static func title(_ key: ExperienceTemplateKey) -> UiMessageKey {
        switch key {
        case .creditCard: .sharedExperienceTemplateCreditCard
        case .bankAccount: .sharedExperienceTemplateBankAccount
        case .airlineLoyalty: .sharedExperienceTemplateAirlineLoyalty
        case .university: .sharedExperienceTemplateUniversity
        case .employer: .sharedExperienceTemplateEmployer
        case .citizenshipVisa: .sharedExperienceTemplateCitizenshipVisa
        case .propertyManagement: .sharedExperienceTemplatePropertyManagement
        }
    }
}
