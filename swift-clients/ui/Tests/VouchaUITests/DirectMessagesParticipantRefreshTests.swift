import Foundation
import Observation
import ViewInspector
@testable import VouchaAPI
import VouchaDesignSystem
@testable import VouchaFeatures
import VouchaLocalization
import VouchaModels
import VouchaTestSupport
import XCTest

@MainActor
final class DirectMessagesParticipantRefreshTests: NativeRouteSurfaceViewModelTestCase {
    private let inbox = "/api/v1/my/messages"
    private let id = "00000000-0000-7000-8000-000000000101"
    private let bob = "00000000-0000-7000-8000-000000000003"
    private var path: String {
        "\(inbox)/\(id)"
    }

    private var roster: String {
        "\(path)/participants"
    }

    private func thread() throws -> DirectMessagesViewModel {
        let conversation = try JSONDecoder.vouchaFixtureDecoder.decode(
            DirectConversationResponse.self, from: ApiFixtureLoader.data("native.messages.conversation.default")
        ).conversation
        let model = try DirectMessagesViewModel(client: makeClient(), currentUserId: conversation.createdById)
        model.selectedConversationId = id
        model.conversations = [conversation.withParticipantUsernames(["former"])]
        CannedFeedURLProtocol.handlers[path] = (ApiFixtureLoader.data("native.messages.conversation.default"), 200)
        CannedFeedURLProtocol.requestHandlers["POST \(roster)"] = (
            ApiFixtureLoader.data("native.messages.participant-add.default"), 200
        )
        CannedFeedURLProtocol.requestHandlers["GET \(roster)"] = (
            ApiFixtureLoader.data("native.messages.participants.default"), 200
        )
        return model
    }

    func testOlderInboxReloadRetainsActiveRosterWhenConversationMetadataFails() async throws {
        let model = try thread()
        let data = ApiFixtureLoader.data("native.messages.conversations.default")
        var page = try XCTUnwrap(JSONSerialization.jsonObject(with: data) as? [String: Any])
        var rows = try XCTUnwrap(page["results"] as? [[String: Any]])
        rows[0]["participant_usernames"] = ["former"]
        rows[0]["title"] = "New activity"
        rows[0]["updated_at"] = "2026-07-01T10:12:00Z"
        page["results"] = rows
        CannedFeedURLProtocol.handlers[inbox] = try (JSONSerialization.data(withJSONObject: page), 200)
        CannedFeedURLProtocol.handlers[path] = (Data(), 500)
        CannedFeedURLProtocol.suspendResponse(path: inbox)
        let reload = Task { await model.reloadInbox() }
        let pending = await CannedFeedURLProtocol.waitForSuspendedResponse(path: inbox)
        XCTAssertTrue(pending)
        await model.addParticipant(userId: bob)
        CannedFeedURLProtocol.releaseResponse(path: inbox)
        await reload.value

        XCTAssertEqual(model.conversations.first?.participantUsernames, ["alice", "bob"])
        XCTAssertEqual(model.conversations.first?.title, "New activity")
        XCTAssertEqual(model.conversations.first?.updatedAt, DirectMessagesTestJSON.date("2026-07-01T10:12:00Z"))
        XCTAssertEqual(model.conversations.last?.participantUsernames, ["casey"])
        XCTAssertTrue(model.hasMoreConversations)
    }

    func testFailedInboxReloadDoesNotRollBackAnAddedMember() async throws {
        let model = try thread()
        CannedFeedURLProtocol.handlers[inbox] = (Data(), 500)
        CannedFeedURLProtocol.suspendResponse(path: inbox)
        let reload = Task { await model.reloadInbox() }
        let pending = await CannedFeedURLProtocol.waitForSuspendedResponse(path: inbox)
        XCTAssertTrue(pending)
        await model.addParticipant(userId: bob)
        CannedFeedURLProtocol.releaseResponse(path: inbox)
        await reload.value

        XCTAssertEqual(model.conversations.first?.participantUsernames, ["alice", "bob"])
    }

    func testPostSendFallbackCannotReplaceANewerRoster() async throws {
        let model = try thread()
        CannedFeedURLProtocol.handlers["\(path)/messages"] = (
            ApiFixtureLoader.data("native.messages.send.default"),
            200
        )
        CannedFeedURLProtocol.handlers[inbox] = (Data(), 500)
        CannedFeedURLProtocol.suspendResponse(path: roster)
        let send = Task { await model.sendMessage(text: "Sent from native") }
        let pending = await CannedFeedURLProtocol.waitForSuspendedResponse(path: roster)
        XCTAssertTrue(pending)
        let add = Task { await model.addParticipant(userId: bob) }
        let adding = await CannedFeedURLProtocol.waitForSuspendedResponse(path: roster, minimumCount: 2)
        XCTAssertTrue(adding)
        if adding {
            CannedFeedURLProtocol.releaseNewestResponse(path: roster)
            await add.value
        }
        CannedFeedURLProtocol.releaseResponse(path: roster)
        await add.value
        let sent = await send.value

        XCTAssertTrue(sent)
        XCTAssertEqual(model.conversations.first?.participantUsernames, ["alice", "bob"])
    }

    func testSameThreadRefreshDoesNotDiscardQueuedMembershipChange() async throws {
        let model = try thread()
        let deletePath = "\(roster)/\(bob)"
        CannedFeedURLProtocol.handlers[deletePath] = (Data(), 204)
        CannedFeedURLProtocol.handlers["\(path)/messages"] = (
            Data(#"{"results":[],"page_info":{"has_next_page":false}}"#.utf8),
            200
        )
        CannedFeedURLProtocol.suspendResponse(path: roster)
        let add = Task { await model.addParticipant(userId: bob) }
        let pending = await CannedFeedURLProtocol.waitForSuspendedResponse(path: roster)
        XCTAssertTrue(pending)
        let queued = expectation(description: "Removal waits behind pending addition")
        withObservationTracking { _ = model.isChangingParticipants } onChange: { queued.fulfill() }
        let remove = Task { await model.removeParticipant(userId: bob) }
        let admissionTimeout: TimeInterval = 5
        await fulfillment(of: [queued], timeout: admissionTimeout)
        let refresh = Task { await model.loadThread(conversationId: id) }
        let refreshing = await CannedFeedURLProtocol.waitForSuspendedResponse(path: roster, minimumCount: 2)
        XCTAssertTrue(refreshing)
        CannedFeedURLProtocol.releaseResponse(path: roster)
        await refresh.value
        await add.value
        await remove.value

        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(deletePath), 1)
        XCTAssertEqual(model.participants.map(\.username), ["fixtureuser", "alice"])
    }

    func testReopenedThreadReconcilesSuccessfulAdd() async throws {
        let model = try thread()
        CannedFeedURLProtocol.suspendResponse(path: roster)
        let add = Task { await model.addParticipant(userId: bob) }
        let pending = await CannedFeedURLProtocol.waitForSuspendedResponse(path: roster)
        XCTAssertTrue(pending)
        model.selectedConversationId = "other"
        model.selectedConversationId = id
        let read = Task { await model.loadParticipants(conversationId: id, generation: 0) }
        let loading = await CannedFeedURLProtocol.waitForSuspendedResponse(path: roster, minimumCount: 2)
        XCTAssertTrue(loading)
        if loading {
            CannedFeedURLProtocol.releaseNewestResponse(path: roster)
            await read.value
        }
        CannedFeedURLProtocol.releaseResponse(path: roster)
        await read.value
        await add.value

        XCTAssertEqual(model.participants.map(\.username), ["fixtureuser", "alice", "bob"])
        XCTAssertEqual(model.conversations.first?.participantUsernames, ["alice", "bob"])
    }

    func testLeaveClearsOnlyTheReopenedConversation() async throws {
        for reopen in [false, true] {
            let model = try thread()
            let owner = try XCTUnwrap(model.currentUserId)
            let leavePath = "\(roster)/\(owner)"
            CannedFeedURLProtocol.handlers[leavePath] = (Data(), 204)
            CannedFeedURLProtocol.suspendResponse(path: leavePath)
            let leave = Task { await model.removeParticipant(userId: owner) }
            let pending = await CannedFeedURLProtocol.waitForSuspendedResponse(path: leavePath)
            XCTAssertTrue(pending)
            model.selectedConversationId = "other"
            if reopen { model.selectedConversationId = id }
            CannedFeedURLProtocol.releaseResponse(path: leavePath)
            await leave.value

            XCTAssertEqual(model.selectedConversationId, reopen ? nil : "other")
            XCTAssertTrue(model.conversations.isEmpty)
        }
    }

    func testOtherConversationChangeDoesNotDiscardSendFallback() async throws {
        let model = try thread()
        model.conversations = []
        CannedFeedURLProtocol.handlers["\(path)/messages"] = (
            ApiFixtureLoader.data("native.messages.send.default"),
            200
        )
        CannedFeedURLProtocol.handlers[inbox] = (Data(), 500)
        CannedFeedURLProtocol.suspendResponse(path: roster)
        let send = Task { await model.sendMessage(text: "Sent from native") }
        let pending = await CannedFeedURLProtocol.waitForSuspendedResponse(path: roster)
        XCTAssertTrue(pending)
        model.selectedConversationId = "conversation-1"
        CannedFeedURLProtocol.handlers["\(inbox)/conversation-1/participants"] = (
            DirectMessagesTestJSON.participantAdded,
            200
        )
        CannedFeedURLProtocol.handlers["\(inbox)/conversation-1"] = (Data(), 500)
        await model.addParticipant(userId: "user-2")
        CannedFeedURLProtocol.releaseResponse(path: roster)
        let sent = await send.value

        XCTAssertTrue(sent)
        XCTAssertEqual(model.conversations.map(\.id), [id])
        XCTAssertEqual(model.conversations.first?.participantUsernames, ["alice"])
    }

    func testRemovalRetainsOwnerDuringSameThreadRefresh() async throws {
        let model = try thread()
        await model.addParticipant(userId: bob)
        CannedFeedURLProtocol.handlers["\(roster)/\(bob)"] = (Data(), 204)
        CannedFeedURLProtocol.handlers["\(path)/messages"] = (
            Data(#"{"results":[],"page_info":{"has_next_page":false}}"#.utf8), 200
        )
        CannedFeedURLProtocol.suspendResponse(path: roster)
        let refresh = Task { await model.loadThread(conversationId: id) }
        let loading = await CannedFeedURLProtocol.waitForSuspendedResponse(path: roster)
        XCTAssertTrue(loading)
        let remove = Task { await model.removeParticipant(userId: bob) }
        let pending = await CannedFeedURLProtocol.waitForSuspendedResponse(path: roster, minimumCount: 2)
        XCTAssertTrue(pending)
        CannedFeedURLProtocol.releaseResponse(path: roster)
        await remove.value
        await refresh.value

        XCTAssertTrue(model.isOwner)
        XCTAssertEqual(model.participants.map(\.username), ["fixtureuser", "alice"])
    }

    func testOldSessionCannotReconcileAReopenedConversation() async throws {
        let model = try thread()
        CannedFeedURLProtocol.suspendResponse(path: roster)
        let add = Task { await model.addParticipant(userId: bob) }
        let pending = await CannedFeedURLProtocol.waitForSuspendedResponse(path: roster)
        XCTAssertTrue(pending)
        model.clearSelectedConversation()
        model.client.fenceSessionRequests()
        model.selectedConversationId = id
        CannedFeedURLProtocol.releaseResponse(path: roster)
        await add.value
        await model.addParticipant(userId: bob)

        XCTAssertTrue(model.participants.isEmpty)
        XCTAssertEqual(model.conversations.first?.participantUsernames, ["former"])
        XCTAssertEqual(CannedFeedURLProtocol.capturedMethods, ["POST"])
    }

    private func rosterPages() throws -> [Data] {
        let raw = ApiFixtureLoader.data("native.messages.participants.default")
        let page = try XCTUnwrap(JSONSerialization.jsonObject(with: raw) as? [String: Any])
        let members = try XCTUnwrap(page["results"] as? [[String: Any]])
        let first = try JSONSerialization.data(withJSONObject: [
            "results": [members[1]], "page_info": ["has_next_page": true, "end_cursor": "opaque-next"]
        ])
        let second = try JSONSerialization.data(withJSONObject: [
            "results": [members[0]], "page_info": ["has_next_page": false]
        ])
        return [first, second]
    }

    func testOverlappingRosterPageClearsWithheldAvatarInPlace() async throws {
        let model = try thread()
        let pages = try rosterPages()
        let raw = ApiFixtureLoader.data("native.messages.participants.default")
        var page = try XCTUnwrap(JSONSerialization.jsonObject(with: raw) as? [String: Any])
        var members = try XCTUnwrap(page["results"] as? [[String: Any]])
        XCTAssertNotNil(members[1].removeValue(forKey: "profile_image_placement"))
        page["results"] = members
        CannedFeedURLProtocol.requestHandlers["GET \(roster)"] = nil
        CannedFeedURLProtocol.queuedHandlers[roster] = try [
            (pages[0], 200, 0), (JSONSerialization.data(withJSONObject: page), 200, 0)
        ]
        await model.loadParticipants(conversationId: id, generation: model.threadLoadGeneration)

        XCTAssertEqual(model.participants.map(\.username), ["alice", "fixtureuser"])
        XCTAssertTrue(model.isOwner)
        let surface = DirectMessagesSurface(viewModel: model, routeMatch: nil)
        let avatars = try surface.participantSection.inspect().findAll(Avatar.self)
        XCTAssertNil(try XCTUnwrap(avatars.first).actualView().imageURL)
        XCTAssertNoThrow(try surface.participantSection.inspect().find(text: "@alice"))
    }

    func testReopenedRemovalLoadsAllPagesBeforeMetadataEvenWithOldReadPending() async throws {
        let model = try thread()
        let deletion = "\(roster)/\(bob)"
        CannedFeedURLProtocol.handlers[deletion] = (Data(), 204)
        CannedFeedURLProtocol.suspendResponse(path: deletion)
        let remove = Task { await model.removeParticipant(userId: bob) }
        let deleting = await CannedFeedURLProtocol.waitForSuspendedResponse(path: deletion)
        XCTAssertTrue(deleting)
        model.clearSelectedConversation()
        CannedFeedURLProtocol.handlers["\(path)/messages"] = (
            Data(#"{"results":[],"page_info":{"has_next_page":false}}"#.utf8), 200
        )
        CannedFeedURLProtocol.handlers[path] = (Data(), 500)
        let pages = try rosterPages()
        CannedFeedURLProtocol.requestHandlers["GET \(roster)"] = nil
        CannedFeedURLProtocol.queuedHandlers[roster] = [
            (ApiFixtureLoader.data("native.messages.participants.default"), 200, 0),
            (pages[0], 200, 0), (pages[1], 200, 0)
        ]
        CannedFeedURLProtocol.suspendResponse(path: roster)
        let reopen = Task { await model.loadThread(conversationId: id) }
        let pending = await CannedFeedURLProtocol.waitForSuspendedResponse(path: roster)
        XCTAssertTrue(pending)
        CannedFeedURLProtocol.releaseResponse(path: deletion)
        for _ in pages {
            let waiting = await CannedFeedURLProtocol.waitForSuspendedResponse(
                path: roster, minimumCount: 2, timeout: .seconds(5)
            )
            XCTAssertTrue(waiting)
            guard waiting else { break }
            CannedFeedURLProtocol.releaseNewestResponse(path: roster)
        }
        CannedFeedURLProtocol.releaseResponse(path: roster)
        await remove.value
        await reopen.value

        XCTAssertTrue(model.isOwner)
        XCTAssertEqual(model.participants.map(\.username), ["alice", "fixtureuser"])
        XCTAssertEqual(model.conversations.first?.participantUsernames, ["alice"])
        let queries = CannedFeedURLProtocol.capturedURLs.filter { $0.path == roster }.compactMap(\.query)
        XCTAssertEqual(queries, ["after=opaque-next"])
    }

    func testInitialRosterFailureOffersOneVisibleRetryWithDraftIntact() async throws {
        let model = try thread()
        CannedFeedURLProtocol.handlers["\(path)/messages"] = (
            Data(#"{"results":[],"page_info":{"has_next_page":false}}"#.utf8), 200
        )
        CannedFeedURLProtocol.requestHandlers["GET \(roster)"] = (Data(), 500)
        await model.loadThread(conversationId: id)
        let surface = DirectMessagesSurface(
            viewModel: model, routeMatch: nil, initialMessageText: "Private", initialSelectedConversationId: id
        )
        let notice = UiMessages.string(.sharedRequestErrorParticipantRefresh, locale: .english)
        let retry = UiMessages.string(.nativeCommonRetry, locale: .english)
        XCTAssertNoThrow(try surface.recipientReview.inspect().find(text: notice))
        XCTAssertThrowsError(try surface.participantSection.inspect().find(button: retry))
        XCTAssertTrue(try surface.inspect().find(button: "Send").isDisabled())
        CannedFeedURLProtocol.requestHandlers["GET \(roster)"] = (
            ApiFixtureLoader.data("native.messages.participants.default"), 200
        )
        CannedFeedURLProtocol.suspendResponse(path: path)
        try surface.recipientReview.inspect().find(button: retry).tap()
        let refreshing = await CannedFeedURLProtocol.waitForSuspendedResponse(path: path)
        XCTAssertTrue(refreshing)
        let loaded = expectation(description: "Roster retry finished after the inbox row refreshed")
        withObservationTracking { _ = model.threadState } onChange: { loaded.fulfill() }
        CannedFeedURLProtocol.releaseResponse(path: path)
        let timeout: TimeInterval = 5
        await fulfillment(of: [loaded], timeout: timeout)
        guard case .loaded = model.threadState else { return XCTFail("The retry did not finish") }
        XCTAssertEqual(surface.composeState.messageText(for: id), "Private")
        XCTAssertFalse(model.participants.isEmpty)
        XCTAssertFalse(CannedFeedURLProtocol.capturedMethods.contains("POST"))
        XCTAssertFalse(try surface.inspect().find(button: "Send").isDisabled())
    }

    func testFailedSecondPageKeepsFilteredRosterAndRetryNeverRepeatsRemoval() async throws {
        let model = try thread()
        await model.addParticipant(userId: bob)
        let deletion = "\(roster)/\(bob)"
        CannedFeedURLProtocol.handlers[deletion] = (Data(), 204)
        CannedFeedURLProtocol.requestHandlers["GET \(roster)"] = nil
        let pages = try rosterPages()
        CannedFeedURLProtocol.queuedHandlers[roster] = [
            (pages[0], 200, 0), (Data(), 500, 0),
            (pages[0], 200, 0), (pages[1], 200, 0)
        ]
        await model.removeParticipant(userId: bob)

        XCTAssertTrue(model.participantLoadFailed)
        XCTAssertEqual(model.participants.map(\.username), ["fixtureuser", "alice"])
        XCTAssertTrue(model.isOwner)
        let surface = DirectMessagesSurface(viewModel: model, routeMatch: nil)
        let retryTitle = UiMessages.string(.nativeCommonRetry, locale: .english)
        XCTAssertNoThrow(try surface.recipientReview.inspect().find(button: retryTitle))
        await model.retryParticipants()

        XCTAssertFalse(model.participantLoadFailed)
        XCTAssertEqual(model.participants.map(\.username), ["alice", "fixtureuser"])
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(deletion), 1)
        XCTAssertThrowsError(try surface.recipientReview.inspect().find(button: retryTitle))
        guard case .loaded = model.threadState else { return XCTFail("Roster retry did not restore loaded state") }
    }

    func testRepeatedCursorFailsWithoutPublishingPartialRoster() async throws {
        let model = try thread()
        let page = try rosterPages()[0]
        CannedFeedURLProtocol.requestHandlers["GET \(roster)"] = (page, 200)
        await model.loadParticipants(conversationId: id, generation: model.threadLoadGeneration)
        XCTAssertTrue(model.participantLoadFailed)
        XCTAssertTrue(model.participants.isEmpty)
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(roster), 2)
    }
}
