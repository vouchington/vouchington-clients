import Foundation
import ViewInspector
@testable import VouchaAPI
@testable import VouchaFeatures
import VouchaLocalization
import VouchaModels
import XCTest

@MainActor
final class NativeExperienceComposeTests: NativeRouteSurfaceViewModelTestCase {
    func testEachOtherTemplateSendsItsKeyAndCannotPublishWithoutAResult() throws {
        let attempts: [(ExperienceTemplateKey, String)] = [
            (.airlineLoyalty, "join"), (.university, "apply"), (.employer, "apply"),
            (.citizenshipVisa, "apply"), (.propertyManagement, "apply")
        ]
        for (template, attempt) in attempts {
            let viewModel = try composer()
            viewModel.experienceTemplateKey = template
            viewModel.experience = .example(attempt: attempt)
            XCTAssertTrue(viewModel.canSubmit, template.rawValue)

            let body = try body(viewModel)
            XCTAssertEqual(body["experience_template_key"] as? String, template.rawValue)
            let fields = try XCTUnwrap(body["structured_data"] as? [String: Any])
            XCTAssertEqual(fields["attempt"] as? String, attempt)
            XCTAssertEqual(fields["result"] as? String, "approved")

            viewModel.experience.result = ""
            XCTAssertFalse(viewModel.canSubmit, template.rawValue)
        }
    }

    func testBankAmountsRequireValidRangesAndMonthUsesFirstDay() throws {
        let model = try composer()
        model.experienceTemplateKey = .bankAccount
        model.experience = .example()
        model.experience.monthOnly = true
        model.experience.finances.minimum = "200"
        model.experience.finances.maximum = "100"
        XCTAssertFalse(model.canSubmit)
        model.experience.finances.maximum = "500"
        model.experience.finances.bonus = "150"
        model.experience.finances.accountType = "savings"
        model.experience.finances.deposit = false
        XCTAssertTrue(model.canSubmit)
        let fields = try XCTUnwrap(body(model)["structured_data"] as? [String: Any])
        XCTAssertEqual(fields["occurred_precision"] as? String, "month")
        XCTAssertTrue(try XCTUnwrap(fields["application_date"] as? String).hasSuffix("-01"))
        XCTAssertEqual(fields["account_type"] as? String, "savings")
        XCTAssertEqual(fields["direct_deposit_setup"] as? Bool, false)
        XCTAssertEqual((fields["bonus_amount"] as? [String: Any])?["amount"] as? Int, 15_000)
        model.experience.attempt = "sign_up_bonus"
        XCTAssertTrue(model.experience.result.isEmpty)
        XCTAssertFalse(model.canSubmit)
    }

    func testFreeFormSendsNoTemplateKey() throws {
        let body = try body(composer())

        XCTAssertNil(body["experience_template_key"])
        XCTAssertEqual((body["structured_data"] as? [String: Any])?["outcome_text"] as? String, "Worked well")
    }

    func testServerFieldErrorShowsItsMessageUntilTheFormChanges() async throws {
        CannedFeedURLProtocol.handlers["/api/v1/posts"] = (
            Data(#"{"message":"x","code":"STRUCTURED_DATA_FIELD_REQUIRED","field":"result"}"#.utf8), 422
        )
        let viewModel = try composer()
        viewModel.turnstileToken = "turnstile-token"

        await viewModel.publish()

        XCTAssertEqual(viewModel.experienceFieldError, .sharedExperienceFormResultRequired)
        let message = UiMessages.string(.sharedExperienceFormResultRequired, locale: .english)
        let view = NativeExperienceFields(viewModel: viewModel).environment(\.locale, Locale(identifier: "en"))
        XCTAssertNoThrow(try view.inspect().find(text: message))

        viewModel.experience.outcomeText = "Revised"
        XCTAssertNil(viewModel.experienceFieldError)
    }

    func testARefusalThatArrivesAfterAnEditShowsOnlyTheFormMessage() async throws {
        let path = "/api/v1/posts"
        CannedFeedURLProtocol.handlers[path] = (
            Data(#"{"message":"x","code":"STRUCTURED_DATA_FIELD_REQUIRED","field":"result"}"#.utf8), 422
        )
        CannedFeedURLProtocol.suspendResponse(path: path)
        let viewModel = try composer()
        viewModel.turnstileToken = "turnstile-token"

        let publishing = Task { await viewModel.publish() }
        let suspended = await CannedFeedURLProtocol.waitForSuspendedResponse(path: path)
        XCTAssertTrue(suspended)
        viewModel.experience.outcomeText = ""
        CannedFeedURLProtocol.releaseResponse(path: path)
        await publishing.value

        XCTAssertFalse(viewModel.isLoading)
        XCTAssertEqual(viewModel.experienceFieldError, .sharedExperienceFormSubmitInvalid)
        let message = UiMessages.string(.sharedExperienceFormSubmitInvalid, locale: .english)
        let view = NativeExperienceFields(viewModel: viewModel).environment(\.locale, Locale(identifier: "en"))
        XCTAssertNoThrow(try view.inspect().find(text: message))
    }

    func testEachRefusedFieldHasTheWebsCopy() throws {
        let cases: [(Bool, String?, ExperienceTemplateKey?, UiMessageKey)] = [
            (true, "credit_score_range", .creditCard, .sharedExperienceFormCreditScoreRangeRequired),
            (false, "credit_score_range", .creditCard, .sharedExperienceFormFieldInvalid),
            (false, "result", nil, .sharedExperienceFormFieldInvalid),
            (true, "topic_ids", .creditCard, .sharedExperienceFormCardRequired),
            (true, "topic_ids", .bankAccount, .sharedExperienceFormBankAccountRequired),
            (true, "topic_ids", .employer, .sharedExperienceFormSubmitInvalid),
            (false, "topic_ids.0", nil, .sharedExperienceFormFieldInvalid),
            (false, "stated_income_range.minimum", .creditCard, .sharedExperienceFormSubmitInvalid),
            (true, nil, nil, .sharedExperienceFormSubmitInvalid)
        ]
        for (isRequired, field, template, expected) in cases {
            let viewModel = try composer()
            viewModel.experienceTemplateKey = template
            let code = isRequired ? StructuredDataFieldFailure.requiredCode : StructuredDataFieldFailure.invalidCode
            let failure = try XCTUnwrap(refusal(code: code, field: field))
            XCTAssertEqual(viewModel.experienceFieldMessage(for: failure), expected, "\(code) \(field ?? "-")")
        }
    }

    private func refusal(code: String, field: String?) -> StructuredDataFieldFailure? {
        do {
            try StructuredDataFieldFailure.check(statusCode: 422, code: code, field: field)
            return nil
        } catch {
            return error as? StructuredDataFieldFailure
        }
    }

    private func composer() throws -> NativePostComposeViewModel {
        let viewModel = try NativePostComposeViewModel(client: makeClient())
        viewModel.postType = .experience
        viewModel.title = "Title"
        viewModel.bodyText = "Body"
        viewModel.experience = .example()
        viewModel.experience.outcomeText = "Worked well"
        return viewModel
    }

    private func body(_ viewModel: NativePostComposeViewModel) throws -> [String: Any] {
        let endpoint = viewModel.makeCreateEndpoint(turnstileToken: "turnstile", idempotencyKey: "key")
        let encoder = JSONEncoder()
        encoder.keyEncodingStrategy = .convertToSnakeCase
        let payload = try XCTUnwrap(endpoint.body)
        let data = try encoder.encode(payload)
        return try XCTUnwrap(JSONSerialization.jsonObject(with: data) as? [String: Any])
    }
}
