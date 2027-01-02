import VouchaLocalization

/// Protocol field names bind composer controls and read-only proof review to the same labels.
enum ExperienceField: String {
    case applicationDate = "application_date"
    case occurredPrecision = "occurred_precision"
    case attempt
    case result
    case outcomeText = "outcome_text"
    case currency
    case creditScoreRange = "credit_score_range"
    case existingRelationship = "existing_relationship"
    case creditLimit = "credit_limit"
    case totalCreditLimitAllCards = "total_credit_limit_all_cards"
    case applicationMethod = "application_method"
    case isBusinessApplication = "is_business_application"
    case hardInquiries12M = "hard_inquiries_12m"
    case cardsOpened24M = "cards_opened_24m"
    case yearsOfCreditHistory = "years_of_credit_history"
    case accountType = "account_type"
    case bonusAmount = "bonus_amount"
    case minimumBalanceRequirement = "minimum_balance_requirement"
    case directDepositSetup = "direct_deposit_setup"
    case bonusRequirements = "bonus_requirements"

    var label: UiMessageKey {
        switch self {
        case .applicationDate: .sharedExperienceTemplateFormDate
        case .occurredPrecision: .sharedExperienceTemplateFormDatePrecision
        case .attempt: .sharedExperienceTemplateFormAttempt
        case .result: .sharedExperienceTemplateFormOutcome
        case .outcomeText: .sharedExperienceTemplateFormOutcomeText
        case .currency: .sharedExperienceTemplateFormCurrency
        case .creditScoreRange: .sharedExperienceTemplateCreditScoreRangeLabel
        case .existingRelationship: .sharedExperienceTemplateExistingRelationship
        case .creditLimit: .sharedExperienceTemplateCreditLimit
        case .totalCreditLimitAllCards: .sharedExperienceTemplateTotalCreditLimitAllCards
        case .applicationMethod: .sharedExperienceTemplateApplicationMethodLabel
        case .isBusinessApplication: .sharedExperienceTemplateIsBusinessApplication
        case .hardInquiries12M: .sharedExperienceTemplateHardInquiries12m
        case .cardsOpened24M: .sharedExperienceTemplateCardsOpened24m
        case .yearsOfCreditHistory: .sharedExperienceTemplateYearsOfCreditHistory
        case .accountType: .sharedExperienceTemplateAccountTypeLabel
        case .bonusAmount: .sharedExperienceTemplateBonusAmount
        case .minimumBalanceRequirement: .sharedExperienceTemplateMinimumBalanceRequirement
        case .directDepositSetup: .sharedExperienceTemplateDirectDepositSetup
        case .bonusRequirements: .sharedExperienceTemplateBonusRequirements
        }
    }

    var options: [(String, UiMessageKey)] {
        switch self {
        case .occurredPrecision:
            [("day", .sharedExperienceTemplateFormDay), ("month", .sharedExperienceTemplateFormMonth)]
        case .creditScoreRange:
            [
                ("300-579", .sharedExperienceTemplateCreditScoreRangeRange300579),
                ("580-669", .sharedExperienceTemplateCreditScoreRangeRange580669),
                ("670-739", .sharedExperienceTemplateCreditScoreRangeRange670739),
                ("740-799", .sharedExperienceTemplateCreditScoreRangeRange740799),
                ("800-850", .sharedExperienceTemplateCreditScoreRangeRange800850)
            ]
        case .applicationMethod:
            [
                ("online", .sharedExperienceTemplateApplicationMethodOnline),
                ("phone", .sharedExperienceTemplateApplicationMethodPhone),
                ("in_branch", .sharedExperienceTemplateApplicationMethodInBranch),
                ("pre_approved", .sharedExperienceTemplateApplicationMethodPreApproved)
            ]
        case .accountType:
            [
                ("checking", .sharedExperienceTemplateAccountTypeChecking),
                ("savings", .sharedExperienceTemplateAccountTypeSavings),
                ("cd", .sharedExperienceTemplateAccountTypeCd),
                ("money_market", .sharedExperienceTemplateAccountTypeMoneyMarket)
            ]
        default: []
        }
    }
}
