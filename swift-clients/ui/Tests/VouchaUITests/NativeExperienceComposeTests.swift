import Foundation
import ViewInspector
@testable import VouchaAPI
@testable import VouchaFeatures
import VouchaLocalization
import VouchaModels
import XCTest

@MainActor
final class NativeExperienceComposeTests: NativeRouteSurfaceViewModelTestCase {
    private static let templated = """
    {"topic_ids":["11111111-1111-4111-8111-111111111111"],"attempt":"apply","result":"approved",
    "application_date":"2026-03-01"}
    """

    private static let freeForm = """
    {"topic_ids":["11111111-1111-4111-8111-111111111111"],"outcome_text":"Worked well",
    "application_date":"2026-03-01"}
    """

    func testEachOtherTemplateSendsItsKeyAndCannotPublishWithoutAResult() throws {
        let attempts: [(ExperienceTemplateKey, String)] = [
            (.airlineLoyalty, "join"), (.university, "apply"), (.employer, "apply"),
            (.citizenshipVisa, "apply"), (.propertyManagement, "apply")
        ]
        for (template, attempt) in attempts {
            let viewModel = try composer(Self.templated.replacingOccurrences(of: "apply", with: attempt))
            viewModel.experienceTemplateKey = template
            XCTAssertTrue(viewModel.canSubmit, template.rawValue)

            let body = try body(viewModel)
            XCTAssertEqual(body["experience_template_key"] as? String, template.rawValue)
            let fields = try XCTUnwrap(body["structured_data"] as? [String: Any])
            XCTAssertEqual(fields["attempt"] as? String, attempt)
            XCTAssertEqual(fields["result"] as? String, "approved")

            viewModel.experienceStructuredDataJSON = viewModel.experienceStructuredDataJSON
                .replacingOccurrences(of: #""result":"approved","#, with: "")
            XCTAssertFalse(viewModel.canSubmit, template.rawValue)
        }
    }

    func testFreeFormSendsNoTemplateKey() throws {
        let body = try body(composer(Self.freeForm))

        XCTAssertNil(body["experience_template_key"])
        XCTAssertEqual((body["structured_data"] as? [String: Any])?["outcome_text"] as? String, "Worked well")
    }

    func testServerFieldErrorShowsItsMessageUntilTheFormChanges() async throws {
        CannedFeedURLProtocol.handlers["/api/v1/posts"] = (
            Data(#"{"message":"x","code":"STRUCTURED_DATA_FIELD_REQUIRED","field":"result"}"#.utf8), 422
        )
        let viewModel = try composer(Self.freeForm)
        viewModel.turnstileToken = "turnstile-token"

        await viewModel.publish()

        XCTAssertEqual(viewModel.experienceFieldError, .sharedExperienceFormResultRequired)
        let message = UiMessages.string(.sharedExperienceFormResultRequired, locale: .english)
        let view = NativeExperienceFields(viewModel: viewModel).environment(\.locale, Locale(identifier: "en"))
        XCTAssertNoThrow(try view.inspect().find(text: message))

        viewModel.experienceStructuredDataJSON = Self.freeForm
        XCTAssertNil(viewModel.experienceFieldError)
    }

    func testARefusalThatArrivesAfterAnEditShowsOnlyTheFormMessage() async throws {
        let path = "/api/v1/posts"
        CannedFeedURLProtocol.handlers[path] = (
            Data(#"{"message":"x","code":"STRUCTURED_DATA_FIELD_REQUIRED","field":"result"}"#.utf8), 422
        )
        CannedFeedURLProtocol.suspendResponse(path: path)
        let viewModel = try composer(Self.freeForm)
        viewModel.turnstileToken = "turnstile-token"

        let publishing = Task { await viewModel.publish() }
        let suspended = await CannedFeedURLProtocol.waitForSuspendedResponse(path: path)
        XCTAssertTrue(suspended)
        viewModel.experienceStructuredDataJSON = "{}"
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
            let viewModel = try composer(Self.freeForm)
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

    private func composer(_ json: String) throws -> NativePostComposeViewModel {
        let viewModel = try NativePostComposeViewModel(client: makeClient())
        viewModel.postType = .experience
        viewModel.title = "Title"
        viewModel.bodyText = "Body"
        viewModel.experienceStructuredDataJSON = json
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
