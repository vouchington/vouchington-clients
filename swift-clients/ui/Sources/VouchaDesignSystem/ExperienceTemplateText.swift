import VouchaLocalization

/// The templates of the web's `ts-shared/experiences`: which results each attempt allows, and each name.
struct ExperienceTemplateText {
    let title: UiMessageKey
    let attempts: [String: Set<String>]
    var hasCreditScoreRange = false

    /// The name of an attempt or a result. `sign_up_bonus` is both.
    static func name(_ value: String?) -> UiVerbatimText? {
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

    private static let application: Set<String> = ["approved", "denied", "pending"]
    private static let offer: Set<String> = ["offer", "denied", "pending"]

    static let templates: [String: Self] = [
        "credit_card": Self(
            title: .sharedExperienceTemplateCreditCard,
            attempts: [
                "apply": application.union(["counter_offer"]),
                "credit_limit_increase": application,
                "retention_call": offer.union(["retention_offer"]),
                "sign_up_bonus": offer.union(["sign_up_bonus"])
            ],
            hasCreditScoreRange: true
        ),
        "bank_account": Self(
            title: .sharedExperienceTemplateBankAccount,
            attempts: ["apply": application, "sign_up_bonus": offer.union(["sign_up_bonus"])],
            hasCreditScoreRange: true
        ),
        "airline_loyalty": Self(
            title: .sharedExperienceTemplateAirlineLoyalty,
            attempts: ["join": application, "redeem": application, "status_match": application]
        ),
        "university": Self(
            title: .sharedExperienceTemplateUniversity,
            attempts: ["apply": application.union(["waitlisted"]), "financial_aid": application]
        ),
        "employer": Self(
            title: .sharedExperienceTemplateEmployer,
            attempts: ["apply": application.union(["offer"]), "promotion": application]
        ),
        "citizenship_visa": Self(
            title: .sharedExperienceTemplateCitizenshipVisa,
            attempts: ["apply": application, "renew": application]
        ),
        "property_management": Self(
            title: .sharedExperienceTemplatePropertyManagement,
            attempts: ["apply": application, "maintenance": ["completed", "denied", "pending"], "renew": application]
        )
    ]
}
