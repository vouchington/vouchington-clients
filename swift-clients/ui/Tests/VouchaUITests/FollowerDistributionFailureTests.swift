import Foundation
import SwiftUI
import ViewInspector
@testable import VouchaAPI
import VouchaCore
@testable import VouchaFeatures
import VouchaLocalization
import XCTest

@MainActor
final class FollowerDistributionFailureTests: NativeRouteSurfaceViewModelTestCase {
    private let share = "/api/v1/posts/p/shares"
    private let send = "/api/v1/posts/p/sends"
    private let withdrawal = "/api/v1/shares/01900000-0000-7000-8000-000000000501"
    private let locale = Locale(identifier: "en")

    func testShareRendersOnlyExplicitUserFacingRefusalAndPreservesDraft() async throws {
        let model = try FollowerDistributionViewModel(client: makeClient(), currentUserId: "me", target: .post("p"))
        let refusal = Data(#"{"user_error_text":" Edit *this* note. ","detail":"private"}"#.utf8)
        let diagnostic = Data(#"{"message":"private","detail":"diagnostic"}"#.utf8)
        CannedFeedURLProtocol.queuedHandlers[share] = [(refusal, 422, 0), (diagnostic, 422, 0), (refusal, 503, 0)]
        model.note = "draft"
        model.noteLimit = 10
        let sheet = ShareNoteSheet(viewModel: model, withNote: true).environment(\.locale, locale)
        for expected in [
            "Edit *this* note.", "Unable to share with followers.",
            "Service temporarily unavailable. Please try again later."
        ] {
            let accepted = await model.share(withNote: true)
            XCTAssertFalse(accepted)
            XCTAssertNoThrow(try sheet.inspect().find(text: expected))
            XCTAssertEqual(model.note, "draft")
            XCTAssertNil(model.shareId)
        }
    }

    func testGatewayFailuresPreserveTheDraftAndShowOutageGuidance() async throws {
        for path in [share, send] {
            let model = try FollowerDistributionViewModel(client: makeClient(), currentUserId: "me", target: .post("p"))
            model.note = "draft"
            model.noteLimit = 10
            for status in [502, 504] {
                CannedFeedURLProtocol.handlers[path] = (Data(), status)
                let accepted = path == share ? await model.share(withNote: true) : await model.send()
                XCTAssertFalse(accepted)
                XCTAssertEqual(model.note, "draft")
                XCTAssertEqual(
                    model.failureMessage(fallback: .nativeSwiftFollowerDistributionUnableToSend),
                    .message(.extractedCommunitiesPersonalEvalsUnavailable)
                )
            }
        }
    }

    func testRefusedNotesUseLocalizedGuidanceAndKeepTheDraft() async throws {
        for (path, fixture) in [
            (share, "native.posts.followers.share-moderated"),
            (send, "native.rss-feed-items.followers.send-moderated")
        ] {
            let model = try FollowerDistributionViewModel(client: makeClient(), currentUserId: "me", target: .post("p"))
            model.note = "draft"
            model.noteLimit = 10
            CannedFeedURLProtocol.handlers[path] = (ApiFixtureLoader.data(fixture), 400)
            let accepted = path == share ? await model.share(withNote: true) : await model.send()
            XCTAssertFalse(accepted)
            XCTAssertEqual(model.note, "draft")
            XCTAssertEqual(
                model.failureMessage(fallback: .nativeSwiftFollowerDistributionUnableToSend),
                .message(.nativeFollowerDistributionNoteRejected)
            )
        }
    }

    func testSendDistinguishesThrottlingFromNetworkFailuresAndResetsTheDeadline() async throws {
        let model = try FollowerDistributionViewModel(client: makeClient(), currentUserId: "me", target: .post("p"))
        model.note = "draft"
        model.noteLimit = 10
        CannedFeedURLProtocol.setResponseHeaders(["Retry-After": "75"], path: send)
        CannedFeedURLProtocol.handlers[send] = (Data(#"{"user_error_text":"private"}"#.utf8), 429)
        let accepted = await model.send()
        XCTAssertFalse(accepted)
        let deadline = try XCTUnwrap(model.submissionFailure?.retryAt)
        let failure = model.failureMessage(fallback: .nativeSwiftFollowerDistributionUnableToSend)
        let time = UiVerbatimText.message(.nativeSwiftRouteSurfaceDateValue, dateParameters: [
            "date": .init(deadline, dateStyle: .numeric, timeStyle: .standard)
        ])
        XCTAssertEqual(failure, .joined([.message(.sharedRateLimitRetryLater), time], separator: " "))
        XCTAssertEqual(model.note, "draft")
        model.clearError()
        XCTAssertNil(model.submissionFailure)
        model.recordSubmissionFailure(URLError(.notConnectedToInternet))
        XCTAssertEqual(
            model.failureMessage(fallback: .nativeSwiftFollowerDistributionUnableToSend),
            .message(.extractedAuthLoginFormUnableToConnectPleaseTryAgainA2f03233)
        )
        model.replaceContext(currentUserId: "new", target: .post("p"))
        XCTAssertNil(model.error)
    }

    func testWithdrawalRetainsTheReceiptAndNeverSaysSharingFailed() async throws {
        let model = try FollowerDistributionViewModel(client: makeClient(), currentUserId: "me", target: .post("p"))
        CannedFeedURLProtocol.handlers[share] = (ApiFixtureLoader.data("native.posts.followers.share"), 202)
        let shared = await model.share()
        XCTAssertTrue(shared)
        CannedFeedURLProtocol.queuedHandlers[withdrawal] = [
            (Data("{}".utf8), 429, 0), (Data(), 502, 0), (Data(), 504, 0),
            (Data("{}".utf8), 403, 0), (Data(), 204, 0)
        ]
        for expected in [
            UiMessageKey.sharedRateLimitRetryLater, .extractedCommunitiesPersonalEvalsUnavailable,
            .extractedCommunitiesPersonalEvalsUnavailable, .nativeFollowerDistributionUnableToWithdraw
        ] {
            let deleted = await model.withdraw()
            XCTAssertFalse(deleted)
            XCTAssertNotNil(model.shareId)
            XCTAssertEqual(model.withdrawalAlertTitle, .sharedDeleteShare)
            XCTAssertEqual(model.withdrawalAlertMessage, .message(expected))
        }
        let deleted = await model.withdraw()
        XCTAssertTrue(deleted)
        XCTAssertNil(model.shareId)
        XCTAssertNil(model.error)
    }
}
