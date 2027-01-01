import Foundation
import ViewInspector
import VouchaCore
@testable import VouchaFeatures
import VouchaLocalization
import XCTest

@MainActor
final class DeliveryReportFailureTests: NativeRouteSurfaceViewModelTestCase {
    func testFailuresAreLocalizedOnlyOnTheAffectedDeliveryAndClearOnAcceptance() async throws {
        let reports = try DeliveryNoteReports(client: makeClient())
        let path = "/api/v1/reports"
        let first = DeliveryNote(deliveryId: "one", senderId: "actor", text: "Text")
        let next = DeliveryNote(deliveryId: "two", senderId: "actor", text: "Other")
        let sheet = DeliveryNoteReportSheet(note: first, reports: reports)
        let cases: [(Int, UiMessageKey)] = [
            (400, .extractedAuthMfaStepUnableToVerifyPleaseTryAgainB7979b96),
            (403, .nativeSwiftDetailReportFailed),
            (408, .extractedAuthLoginFormUnableToConnectPleaseTryAgainA2f03233),
            (422, .sharedExperienceFormSubmitInvalid),
            (429, .sharedRateLimitRetryLater),
            (502, .extractedCommunitiesPersonalEvalsUnavailable),
            (503, .extractedCommunitiesPersonalEvalsUnavailable),
            (504, .extractedCommunitiesPersonalEvalsUnavailable)
        ]
        for (status, key) in cases {
            let body = status == 400 ? #"{"message":"CAPTCHA verification failed"}"# : "{}"
            CannedFeedURLProtocol.handlers[path] = (Data(body.utf8), status)
            let accepted = await reports.submit(first, reason: "spam", comment: "Note", token: "challenge")
            XCTAssertFalse(accepted)
            XCTAssertEqual(reports.failures[first.deliveryId], key)
            XCTAssertNil(reports.failures[next.deliveryId])
            XCTAssertNoThrow(try sheet.inspect().find(text: UiMessages.string(key, locale: .current)))
        }
        CannedFeedURLProtocol.handlers[path] = (Data(), 204)
        let accepted = await reports.submit(first, reason: "spam", comment: "Note", token: "new")
        XCTAssertTrue(accepted)
        XCTAssertNil(reports.failures[first.deliveryId])
    }

    func testMissingProofShowsVerificationMessageWithoutPosting() async throws {
        let reports = try DeliveryNoteReports(client: makeClient())
        let target = DeliveryNote(deliveryId: "one", senderId: "sender", text: "Note")
        let accepted = await reports.submit(target, reason: "spam", comment: "", token: " ")
        XCTAssertFalse(accepted)
        XCTAssertFalse(reports.isPending(target))
        XCTAssertEqual(reports.failures[target.deliveryId], .extractedAuthMfaStepUnableToVerifyPleaseTryAgainB7979b96)
        XCTAssertTrue(CannedFeedURLProtocol.capturedRequests.isEmpty)
    }

    func testConnectionAndVerificationMessagesDoNotEchoServerErrors() {
        XCTAssertEqual(
            DeliveryNoteReports.failure(for: VouchaError.network(URLError(.timedOut))),
            .extractedAuthLoginFormUnableToConnectPleaseTryAgainA2f03233
        )
        XCTAssertEqual(DeliveryNoteReports.failure(for: VouchaError.api(
            statusCode: 400, preconditionCode: VouchaError.turnstileTokenRequired
        )), .extractedAuthMfaStepUnableToVerifyPleaseTryAgainB7979b96)
        XCTAssertEqual(DeliveryNoteReports.failure(for: CocoaError(.fileReadUnknown)), .nativeSwiftDetailReportFailed)
    }
}
