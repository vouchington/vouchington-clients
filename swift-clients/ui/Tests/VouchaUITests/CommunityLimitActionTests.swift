import Foundation
import Observation
import SwiftUI
import ViewInspector
import VouchaCore
@testable import VouchaFeatures
import VouchaLocalization
import XCTest

@MainActor
final class CommunityLimitActionTests: NativeRouteSurfaceViewModelTestCase {
    func testRestrictedJoinExplainsApprovedMembersOnly() async throws {
        CannedFeedURLProtocol.handlers["/api/v1/communities/builders/members"] = (
            Data(#"{"code":"COMMUNITY_APPROVED_MEMBERS_ONLY","message":"restricted"}"#.utf8), 403
        )
        let model = try CommunityDetailViewModel(client: makeClient(), slug: "builders")
        await model.join()
        XCTAssertEqual(model.state, .error(UiMessage(.sharedMembershipJoinApprovedOnly)))
        XCTAssertEqual(CannedFeedURLProtocol.capturedURLs.count, 1)
    }

    func testReassignedSlugCannotReceiveQuestionlessDraft() async throws {
        let path = "/api/v1/communities/builders"
        CannedFeedURLProtocol.handlers[path] = (Data(#"{"application":{"id":"original","name":"Builders"}}"#.utf8), 200)
        CannedFeedURLProtocol.handlers["/api/v1/communities/original/application-questions"] = (
            Data(#"{"questions":[]}"#.utf8), 200
        )
        CannedFeedURLProtocol.handlers[path + "/applications"] = (
            Data(#"{"code":"COMMUNITY_APPLICATION_RECIPIENT_CHANGED","message":"changed"}"#.utf8), 409
        )
        let model = try CommunityDetailViewModel(
            client: makeClient(), slug: "builders", initialTab: .applications, isApplicationFormRoute: true
        )
        await model.load()
        let surface = CommunityWorkspaceSurface(viewModel: model, isSignedIn: true, showSignIn: {})
        try surface.inspect().find(ViewType.TextField.self).setInput("Private draft")
        CannedFeedURLProtocol.suspendResponse(path: path + "/applications")
        defer { CannedFeedURLProtocol.releaseResponse(path: path + "/applications") }
        let barrier = CannedFeedURLProtocol.requestBarrier(path: path + "/applications", method: "POST")
        try surface.inspect().find(button: "Apply").tap()
        _ = try await barrier.wait()
        let questions = "/api/v1/communities/original/application-questions"
        CannedFeedURLProtocol.suspendResponse(path: questions)
        defer { CannedFeedURLProtocol.releaseResponse(path: questions) }
        let reloadBarrier = CannedFeedURLProtocol.requestBarrier(path: questions, method: "GET")
        let reload = Task { await model.load() }
        _ = try await reloadBarrier.wait()
        let changed = expectation(description: "Application rejected")
        withObservationTracking {
            _ = model.applicationRecipientChanged
        } onChange: {
            changed.fulfill()
        }
        CannedFeedURLProtocol.releaseResponse(path: path + "/applications")
        await fulfillment(of: [changed], timeout: 2)
        CannedFeedURLProtocol.releaseResponse(path: questions)
        await reload.value
        XCTAssertTrue(try surface.inspect().find(button: "Apply").isDisabled())
        XCTAssertEqual(model.state, .error(UiMessage(.extractedCommunitiesApplicationFormRecipientChanged)))
        XCTAssertTrue(CannedFeedURLProtocol.capturedBodies
            .contains { $0?.contains(#""community_id":"original""#) == true })
        CannedFeedURLProtocol.handlers[path] = (Data(#"{"application":{"id":"new","name":"New"}}"#.utf8), 200)
        await model.load()
        await model.apply()
        XCTAssertFalse(model.canApply)
        XCTAssertEqual(model.applicationMessage, "Private draft")
        XCTAssertEqual(CannedFeedURLProtocol.capturedURLs.filter { $0.path == path + "/applications" }.count, 1)
    }

    func testReloadCannotReenableSubmissionAndLateFailureKeepsReopenGuidance() async throws {
        try await reloadDuringSubmission(accepted: false)
    }

    func testLateSuccessReportsAcceptanceAfterReloadRejectsRecipient() async throws {
        try await reloadDuringSubmission(accepted: true)
    }

    func testAcceptedSubmissionSurvivesAnOlderReassignedPreview() async throws {
        try await reloadDuringSubmission(accepted: true, postFirst: true)
    }

    func testFailedSubmissionKeepsDraftWhenReassignedPreviewArrivesLast() async throws {
        try await reloadDuringSubmission(accepted: false, postFirst: true)
    }

    private func reloadDuringSubmission(accepted: Bool, postFirst: Bool = false) async throws {
        let path = "/api/v1/communities/builders"
        let post = path + "/applications"
        CannedFeedURLProtocol.handlers[path] = (Data(#"{"application":{"id":"original","name":"Builders"}}"#.utf8), 200)
        CannedFeedURLProtocol.handlers["/api/v1/communities/original/application-questions"] = (
            Data(#"{"questions":[]}"#.utf8), 200
        )
        CannedFeedURLProtocol.handlers[post] = (Data("{}".utf8), accepted ? 200 : 403)
        let model = try CommunityDetailViewModel(
            client: makeClient(), slug: "builders", initialTab: .applications, isApplicationFormRoute: true
        )
        await model.load()
        let surface = CommunityWorkspaceSurface(viewModel: model, isSignedIn: true, showSignIn: {})
        model.applicationMessage = "Private draft"
        CannedFeedURLProtocol.suspendResponse(path: post)
        defer { CannedFeedURLProtocol.releaseResponse(path: post) }
        let submission = Task { await model.apply() }
        guard await CannedFeedURLProtocol.waitForSuspendedResponse(path: post) else {
            return XCTFail("The application was never submitted")
        }
        XCTAssertEqual(CannedFeedURLProtocol.capturedMethods.last, "POST")
        await model.load()
        XCTAssertEqual(model.state, .loaded)
        XCTAssertTrue(try surface.inspect().find(button: "Apply").isDisabled())
        guard !model.canApply else { return XCTFail("Reload admitted another submission") }
        await model.apply()
        CannedFeedURLProtocol.handlers[path] = (Data(#"{"application":{"id":"new","name":"New"}}"#.utf8), 200)
        if postFirst {
            await completeSubmissionBeforePreview(model, path: path, submission: submission, accepted: accepted)
        } else {
            await model.load()
            XCTAssertTrue(model.applicationRecipientChanged)
            XCTAssertEqual(model.state, .loading)
            CannedFeedURLProtocol.releaseResponse(path: post)
            await submission.value
        }
        XCTAssertTrue(model.applicationRecipientChanged)
        XCTAssertEqual(
            model.state,
            accepted ? .loaded : .error(UiMessage(.extractedCommunitiesApplicationFormRecipientChanged))
        )
        await model.load()
        XCTAssertEqual(CannedFeedURLProtocol.capturedURLs.filter { $0.path == post }.count, 1)
        XCTAssertTrue(try surface.inspect().find(button: "Apply").isDisabled())
        if accepted {
            XCTAssertEqual(model.statusMessage, UiMessage(.nativeSwiftCommunityStatusApplicationSubmitted))
            XCTAssertEqual(model.state, .loaded)
            XCTAssertEqual(model.applicationMessage, "")
        } else {
            XCTAssertNil(model.statusMessage)
            XCTAssertEqual(model.state, .error(UiMessage(.extractedCommunitiesApplicationFormRecipientChanged)))
            XCTAssertEqual(model.applicationMessage, "Private draft")
        }
    }

    private func completeSubmissionBeforePreview(
        _ model: CommunityDetailViewModel,
        path: String,
        submission: Task<Void, Never>,
        accepted: Bool
    ) async {
        CannedFeedURLProtocol.suspendResponse(path: path)
        defer { CannedFeedURLProtocol.releaseResponse(path: path) }
        let returningForm = Task { await model.load() }
        guard await CannedFeedURLProtocol.waitForSuspendedResponse(path: path) else {
            return XCTFail("The returning form never requested a preview")
        }
        CannedFeedURLProtocol.releaseResponse(path: path + "/applications")
        if accepted {
            // Acceptance refreshes the form. Deliver that refresh before the older preview.
            guard await CannedFeedURLProtocol.waitForSuspendedResponse(path: path, minimumCount: 2) else {
                return XCTFail("The accepted application never refreshed the form")
            }
            CannedFeedURLProtocol.releaseNewestResponse(path: path)
        }
        await submission.value
        if accepted {
            XCTAssertEqual(model.statusMessage, UiMessage(.nativeSwiftCommunityStatusApplicationSubmitted))
        } else {
            XCTAssertEqual(model.state, .error(UiMessage(.nativeSwiftCommunityStatusActionFailed)))
        }
        CannedFeedURLProtocol.releaseResponse(path: path)
        await returningForm.value
    }

    func testJoinAndPromotionConflictsShowGuidanceWithoutRetryOrReload() async throws {
        for action in ["join", "moderator", "owner", "transfer"] {
            let membership = action == "join"
            let path = "/api/v1/communities/builders/" + (membership ? "members" :
                action == "transfer" ? "ownership-transfers" : "members/user-2")
            for known in [true, false] {
                let before = CannedFeedURLProtocol.capturedURLs.count
                CannedFeedURLProtocol.handlers[path] = (conflict(membership: membership, known: known), 409)
                let model = try CommunityDetailViewModel(client: makeClient(), slug: "builders")
                switch action {
                case "join": await model.join()
                case "moderator": await model.updateMemberRole(userId: "user-2", role: .moderator)
                case "owner": await model.updateMemberRole(userId: "user-2", role: .owner)
                default: await model.transferOwnership(userId: "user-2")
                }
                XCTAssertEqual(model.state, .error(UiMessage(known ?
                        (membership ? .nativeCommunitiesMembershipLimitReached :
                            .nativeCommunitiesModeratorLimitReached) :
                        .nativeSwiftCommunityStatusActionFailed)))
                XCTAssertNil(model.statusMessage)
                XCTAssertEqual(CannedFeedURLProtocol.capturedURLs.count - before, 1)
                XCTAssertEqual(CannedFeedURLProtocol.capturedURLs.last?.path, path)
            }
        }
    }

    func testApplicationApprovalConflictKeepsPendingApplicationWithoutRetry() async throws {
        for known in [true, false] {
            let client = try makeClient()
            let model = CommunityDetailViewModel(
                client: client, slug: "builders", initialTab: .applications, isAdministrator: true
            )
            let applications = "/api/v1/communities/builders/applications"
            CannedFeedURLProtocol.handlers[applications] = (
                ApiFixtureLoader.data("web.communities.applications.default"),
                200
            )
            let page = try await model.loadApplicationRows(client: client, after: nil)
            model.rowPagination.reset(items: page.items)
            let id = try XCTUnwrap(page.items.first?.id)
            XCTAssertTrue(model.canReviewApplication(id))
            let before = CannedFeedURLProtocol.capturedURLs.count
            CannedFeedURLProtocol.handlers[applications + "/" + id] = (conflict(membership: true, known: known), 409)
            await model.approveApplication(applicationId: id)
            XCTAssertEqual(model.state, .error(UiMessage(known ? .nativeCommunitiesMembershipLimitReached :
                    .nativeSwiftCommunityStatusActionFailed)))
            XCTAssertEqual(model.applicationSummaries[id]?.status, "pending")
            XCTAssertEqual(CannedFeedURLProtocol.capturedURLs.count - before, 1)
        }
    }

    func testCreateAndInviteRedemptionConflictsDoNotRetry() async throws {
        for known in [true, false] {
            let client = try makeClient()
            let data = conflict(membership: true, known: known)
            CannedFeedURLProtocol.handlers["/api/v1/communities"] = (data, 409)
            CannedFeedURLProtocol.handlers["/api/v1/communities/invite-redemptions"] = (data, 409)
            let create = CommunityCreateViewModel(client: client)
            create.name = "Builders"
            create.turnstileToken = "verification"
            var before = CannedFeedURLProtocol.capturedURLs.count
            await create.create()
            XCTAssertEqual(create.state, .error(UiMessage(known ? .nativeCommunitiesMembershipLimitReached :
                    .nativeSwiftCommunityStatusUnableToCreateCommunity)))
            XCTAssertNil(create.createdCommunitySlug)
            XCTAssertEqual(CannedFeedURLProtocol.capturedURLs.count - before, 1)
            let redemption = CommunityInviteRedemptionViewModel(client: client, code: "share-once")
            before = CannedFeedURLProtocol.capturedURLs.count
            await redemption.redeem()
            XCTAssertEqual(redemption.state, .error(UiMessage(known ? .nativeCommunitiesMembershipLimitReached :
                    .nativeSwiftCommunityStatusUnableToRedeemInvite)))
            XCTAssertNil(redemption.statusMessage)
            XCTAssertEqual(CannedFeedURLProtocol.capturedURLs.count - before, 1)
        }
    }

    func testCodeToCopyMappingPreservesBothErrorVariantsAndIgnoresUnexpectedCodes() {
        for (code, limit, key) in [
            (
                "COMMUNITY_MEMBERSHIP_LIMIT_REACHED",
                CommunityLimit.membership,
                UiMessageKey.nativeCommunitiesMembershipLimitReached
            ),
            (
                "COMMUNITY_MODERATOR_LIMIT_REACHED",
                CommunityLimit.moderator,
                UiMessageKey.nativeCommunitiesModeratorLimitReached
            )
        ] {
            for error in [
                VouchaError.api(statusCode: 409, preconditionCode: code),
                .apiMessage(statusCode: 409, preconditionCode: code, message: "Server text")
            ] {
                XCTAssertEqual(
                    communityLimitMessage(error, expected: limit, fallback: .nativeSwiftCommunityStatusActionFailed),
                    UiMessage(key)
                )
                XCTAssertEqual(
                    communityLimitMessage(error, expected: nil, fallback: .nativeSwiftCommunityStatusActionFailed),
                    UiMessage(.nativeSwiftCommunityStatusActionFailed)
                )
                XCTAssertEqual(
                    communityLimitMessage(
                        error,
                        expected: limit == .membership ? .moderator : .membership,
                        fallback: .nativeSwiftCommunityStatusActionFailed
                    ),
                    UiMessage(.nativeSwiftCommunityStatusActionFailed)
                )
            }
        }
    }

    private func conflict(membership: Bool, known: Bool) -> Data {
        if !known { return Data(#"{"code":"UNKNOWN_CONFLICT","message":"Conflict"}"#.utf8) }
        return ApiFixtureLoader.data(membership ? "native.communities.membership-cap.join.conflict" :
            "native.communities.moderator-cap.promotion.conflict")
    }
}
