import Foundation
@testable import VouchaDesignSystem
@testable import VouchaLocalization
import VouchaModels
import VouchaTestSupport
import XCTest

final class ExperienceSummaryTests: XCTestCase {
    private let report = [
        "attempt": "retention_call", "result": "retention_offer", "application_date": "2026-02",
        "occurred_precision": "month", "credit_score_range": "740-799", "outcome_text": "Kept my_card"
    ]

    func testSummaryIsLocalizedInWebOrder() throws {
        let post = try makeExperiencePost(template: "credit_card", details: report)
        XCTAssertEqual(
            text(post.cardExperienceSummary, .english),
            "Credit card · Ask for a retention offer · Retention offer · February 2026 · 740-799"
        )
        let french = [
            UiMessages.string(.sharedExperienceTemplateCreditCard, locale: .french),
            UiMessages.string(.sharedExperienceTemplateRetentionCall, locale: .french),
            UiMessages.string(.sharedExperienceTemplateRetentionOffer, locale: .french),
            "février 2026", "740-799"
        ].joined(separator: " · ")
        XCTAssertEqual(text(post.detailExperienceSummary, .french), french)
        XCTAssertNotEqual(text(post.detailExperienceSummary, .english), french)
    }

    func testUnknownValuesAreLeftOut() throws {
        var details = report
        details["result"] = "newer_result"
        XCTAssertEqual(
            try summary(template: "credit_card", details: details),
            "Credit card · Ask for a retention offer · Kept my_card · February 2026 · 740-799"
        )
        details["attempt"] = "newer_attempt"
        details["outcome_text"] = nil
        XCTAssertEqual(
            try summary(template: "credit_card", details: details),
            "Credit card · February 2026 · 740-799"
        )
        XCTAssertEqual(try summary(template: "newer_template", details: details), "February 2026")
        XCTAssertNil(try summary(template: "newer_template", details: ["attempt": "apply", "result": "approved"]))
        XCTAssertNil(try summary(template: "credit_card", details: nil))
    }

    func testResultMustBelongToTheAttempt() throws {
        XCTAssertEqual(
            try summary(template: "bank_account", details: ["attempt": "apply", "result": "waitlisted"]),
            "Bank account · Apply"
        )
        XCTAssertEqual(
            try summary(template: "university", details: [
                "attempt": "apply", "result": "waitlisted", "credit_score_range": "740-799"
            ]),
            "University · Apply · Waitlisted"
        )
    }

    func testOnlyDetailSummarizesAReportWithoutTemplate() throws {
        let post = try makeExperiencePost(
            template: nil, details: ["outcome_text": "Worked well", "application_date": "2026-02-01"]
        )
        XCTAssertNil(post.cardExperienceSummary)
        XCTAssertEqual(text(post.detailExperienceSummary, .english), "Worked well · February 1, 2026")
    }

    func testDeletedPlaceholderAndOtherPostsHaveNoSummary() throws {
        var post = try makeExperiencePost(template: "credit_card", details: report)
        post.deletedAt = Date(timeIntervalSince1970: 0)
        XCTAssertNil(post.detailExperienceSummary)
        XCTAssertNil(post.cardExperienceSummary)
        let hidden = try makeExperiencePost(template: "credit_card", details: report, placeholderState: "unmoderated")
        XCTAssertNil(hidden.detailExperienceSummary)
        let review = try makeExperiencePost(template: "credit_card", details: report, postType: .review)
        XCTAssertNil(review.detailExperienceSummary)
    }

    func testMonthDoesNotMoveWithTheDeviceTimeZone() throws {
        let original = NSTimeZone.default
        defer { NSTimeZone.default = original }
        for zone in ["Pacific/Honolulu", "Pacific/Kiritimati"] {
            NSTimeZone.default = try XCTUnwrap(TimeZone(identifier: zone))
            for date in ["2026-02", "2026-02-01", "2026-02-28"] {
                let month = try summary(template: nil, details: [
                    "application_date": date, "occurred_precision": "month"
                ], card: false)
                XCTAssertEqual(month, "February 2026", "\(date) in \(zone)")
            }
        }
        XCTAssertNil(UiCalendarDate("2026-13", monthOnly: true))
        XCTAssertNil(UiCalendarDate("2026-02-30", monthOnly: false))
        XCTAssertNil(UiCalendarDate("soon", monthOnly: true))
    }

    func testEveryCatalogValueHasAText() throws {
        let strings = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent("Sources/VouchaLocalization/Generated/Resources/en.lproj/Localizable.strings")
        let catalog = try XCTUnwrap(NSDictionary(contentsOf: strings) as? [String: String])
        let published = Set(catalog.keys.filter {
            $0.hasPrefix("shared.experienceTemplate.") && $0.split(separator: ".").count == 3
        })
        let templates = ExperienceTemplateText.templates
        let mapped = Array(templates.values.map(\.title)) + Array(ExperienceTemplateText.names.values)
        let financeLabels: [UiMessageKey] = [
            .sharedExperienceTemplateBonusAmount, .sharedExperienceTemplateBonusRequirements,
            .sharedExperienceTemplateCardsOpened24m, .sharedExperienceTemplateCreditLimit,
            .sharedExperienceTemplateDirectDepositSetup, .sharedExperienceTemplateExistingRelationship,
            .sharedExperienceTemplateHardInquiries12m, .sharedExperienceTemplateIsBusinessApplication,
            .sharedExperienceTemplateMinimumBalanceRequirement, .sharedExperienceTemplateStatedIncomeRange,
            .sharedExperienceTemplateTotalCreditLimitAllCards, .sharedExperienceTemplateYearsOfCreditHistory
        ]
        XCTAssertEqual(Set((mapped + financeLabels).map(\.rawValue)), published)

        let used = templates.values.flatMap { template in
            template.attempts.flatMap { [$0.key] + Array($0.value) }
        }
        XCTAssertEqual(Set(used), Set(ExperienceTemplateText.names.keys))

        let contracts = try XCTUnwrap(JSONSerialization.jsonObject(
            with: Data(contentsOf: ContractRoot.apiContractURL("request-contracts.json"))
        ) as? [String: Any])
        let operation = (contracts["operations"] as? [String: Any])?["GET:/api/v1/posts"] as? [String: Any]
        let query = (operation?["query"] as? [String: Any])?["properties"] as? [String: Any]
        let results = try XCTUnwrap((query?["experience_result"] as? [String: Any])?["enum"] as? [String])
        XCTAssertTrue(Set(results).isSubset(of: Set(used)))
    }

    private func summary(template: String?, details: [String: String]?, card: Bool = true) throws -> String? {
        let post = try makeExperiencePost(template: template, details: details)
        return text(card ? post.cardExperienceSummary : post.detailExperienceSummary, .english)
    }

    private func text(_ summary: UiVerbatimText?, _ locale: UiLocale) -> String? {
        summary.map { UiMessages.string($0, locale: locale) }
    }
}
