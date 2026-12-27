import Foundation
import Observation
@testable import VouchaAPI
@testable import VouchaFeatures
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
}
