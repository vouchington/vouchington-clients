import Foundation
import Observation
import ViewInspector
@testable import VouchaAPI
@testable import VouchaFeatures
@testable import VouchaModels
import VouchaTestSupport
import XCTest

@MainActor
final class DirectMessagesViewModelParticipantInboxTests: NativeRouteSurfaceViewModelTestCase {
    func testTwoAdmittedAddsSendAndCommitRostersInOrder() async throws {
        let path = "/api/v1/my/messages/conversation-1"
        let roster = "\(path)/participants"
        let first = DirectMessagesTestJSON.participantAdded
        var next = try XCTUnwrap(JSONSerialization.jsonObject(with: first) as? [String: Any])
        var member = try XCTUnwrap(next["participant"] as? [String: Any])
        member["id"] = "participant-user-3"
        member["user_id"] = "user-3"
        member["username"] = "cam"
        next["participant"] = member
        next["participants"] = try XCTUnwrap(next["participants"] as? [[String: Any]]) + [member]
        let second = try JSONSerialization.data(withJSONObject: next)
        CannedFeedURLProtocol.queuedHandlers[roster] = [(first, 200, 0), (second, 200, 0)]
        CannedFeedURLProtocol.handlers[path] = (
            conversationEnvelope(title: "", updatedAt: "2026-01-03T00:00:00Z", usernames: nil), 200
        )
        let model = try DirectMessagesViewModel(client: makeClient(), currentUserId: "user-1")
        model.selectedConversationId = "conversation-1"
        CannedFeedURLProtocol.suspendResponse(path: roster)
        let addBob = Task { await model.addParticipant(userId: "user-2") }
        let pending = await CannedFeedURLProtocol.waitForSuspendedResponse(path: roster)
        XCTAssertTrue(pending)

        let queued = expectation(description: "Second add admitted before the first roster returns")
        withObservationTracking { _ = model.isChangingParticipants } onChange: { queued.fulfill() }
        let addCam = Task { await model.addParticipant(userId: "user-3") }
        let admissionTimeout: TimeInterval = 5
        await fulfillment(of: [queued], timeout: admissionTimeout)
        XCTAssertEqual(CannedFeedURLProtocol.capturedMethods, ["POST"])
        CannedFeedURLProtocol.releaseResponse(path: roster)
        await addBob.value
        await addCam.value

        XCTAssertEqual(CannedFeedURLProtocol.capturedMethods, ["POST", "GET", "POST", "GET"])
        XCTAssertEqual(model.participants.map(\.username), ["alice", "bob", "cam"])
        XCTAssertEqual(model.conversations.first?.participantUsernames, ["bob", "cam"])
        XCTAssertFalse(model.isChangingParticipants)
    }

    func testAddingDisablesOtherMembersUntilTheRosterIsCommitted() async throws {
        let path = "/api/v1/my/messages/conversation-1"
        let roster = "\(path)/participants"
        CannedFeedURLProtocol.handlers[roster] = (DirectMessagesTestJSON.participantAdded, 200)
        CannedFeedURLProtocol.handlers[path] = (
            conversationEnvelope(title: "", updatedAt: "2026-01-03T00:00:00Z", usernames: nil), 200
        )
        let model = try DirectMessagesViewModel(client: makeClient(), currentUserId: "user-1")
        model.selectedConversationId = "conversation-1"
        model.participantAddPolicy = .allMembers
        model.participantUserResults = try [DirectMessagesTestJSON.decode(#"{"id":"user-3","username":"cam"}"#)]
        let surface = DirectMessagesSurface(viewModel: model, routeMatch: nil)
        CannedFeedURLProtocol.suspendResponse(path: roster)
        let add = Task { await model.addParticipant(userId: "user-2") }
        let pending = await CannedFeedURLProtocol.waitForSuspendedResponse(path: roster)
        XCTAssertTrue(pending)
        XCTAssertTrue(try surface.participantSection.inspect().find(button: "Add @cam").isDisabled())
        CannedFeedURLProtocol.releaseResponse(path: roster)
        await add.value
        XCTAssertFalse(try surface.participantSection.inspect().find(button: "Add @cam").isDisabled())
    }

    func testAddReplacesDepartedMemberInThreadAndHeaderEvenWhenMetadataRefreshFails() async throws {
        let response = ApiFixtureLoader.data("native.messages.participant-add.default")
        let detail = try JSONDecoder.vouchaFixtureDecoder.decode(
            DirectConversationResponse.self, from: ApiFixtureLoader.data("native.messages.conversation.default")
        )
        let conversation = detail.conversation
        let path = "/api/v1/my/messages/\(conversation.id)"
        let model = try DirectMessagesViewModel(client: makeClient(), currentUserId: conversation.createdById)
        model.selectedConversationId = conversation.id
        model.participants = [participant(userId: "former", username: "former")]
        model.conversations = [conversation.withParticipantUsernames(["former"])]
        CannedFeedURLProtocol.handlers["\(path)/participants"] = (response, 200)
        CannedFeedURLProtocol.handlers[path] = (Data(), 500)

        await model.addParticipant(userId: "00000000-0000-7000-8000-000000000003")

        XCTAssertEqual(model.participants.map(\.username), ["fixtureuser", "alice", "bob"])
        XCTAssertEqual(model.conversations.first?.participantUsernames, ["alice", "bob"])
        XCTAssertTrue(model.isOwner)
        XCTAssertEqual(CannedFeedURLProtocol.capturedMethods, ["POST", "GET"])
    }

    func testOlderParticipantPageCannotReplaceTheAddResponse() async throws {
        let path = "/api/v1/my/messages/conversation-1"
        let rosterPath = "\(path)/participants"
        CannedFeedURLProtocol.requestHandlers["GET \(rosterPath)"] = (
            participantsPage(usernames: ["alice", "former"]),
            200
        )
        CannedFeedURLProtocol.requestHandlers["POST \(rosterPath)"] = (DirectMessagesTestJSON.participantAdded, 200)
        CannedFeedURLProtocol.handlers[path] = (
            conversationEnvelope(title: "", updatedAt: "2026-01-03T00:00:00Z", usernames: nil), 200
        )
        let model = try DirectMessagesViewModel(client: makeClient(), currentUserId: "user-1")
        model.selectedConversationId = "conversation-1"
        CannedFeedURLProtocol.suspendResponse(path: rosterPath)
        let initial = Task { await model.loadParticipants(conversationId: "conversation-1", generation: 0) }
        let loading = await CannedFeedURLProtocol.waitForSuspendedResponse(path: rosterPath)
        XCTAssertTrue(loading)

        let add = Task { await model.addParticipant(userId: "user-2") }
        let pending = await CannedFeedURLProtocol.waitForSuspendedResponse(path: rosterPath, minimumCount: 2)
        XCTAssertTrue(pending)
        if pending {
            CannedFeedURLProtocol.releaseNewestResponse(path: rosterPath)
            await add.value
        }
        CannedFeedURLProtocol.releaseResponse(path: rosterPath)
        await initial.value
        await add.value

        XCTAssertEqual(model.participants.map(\.username), ["alice", "bob"])
        XCTAssertEqual(model.conversations.first?.participantUsernames, ["bob"])
    }

    func testAddParticipantRefreshesInboxConversationRow() async throws {
        CannedFeedURLProtocol.handlers["/api/v1/my/messages/conversation-1/participants"] = (
            DirectMessagesTestJSON.participantAdded, 200
        )
        CannedFeedURLProtocol.handlers["/api/v1/my/messages/conversation-1"] = (
            conversationEnvelope(
                title: "",
                updatedAt: "2026-01-03T00:00:00Z",
                usernames: ["departed"]
            ),
            200
        )
        let viewModel = try DirectMessagesViewModel(client: makeClient(), currentUserId: "user-1")
        viewModel.selectedConversationId = "conversation-1"
        viewModel.conversations = [
            conversation(title: "Alice", updatedAt: "2026-01-01T00:00:00Z", usernames: ["alice"])
        ]

        await viewModel.addParticipant(userId: "user-2")

        XCTAssertEqual(CannedFeedURLProtocol.capturedMethods, ["POST", "GET"])
        XCTAssertEqual(CannedFeedURLProtocol.capturedURLs.map(\.path), [
            "/api/v1/my/messages/conversation-1/participants",
            "/api/v1/my/messages/conversation-1"
        ])
        XCTAssertEqual(viewModel.participants.map(\.userId), ["user-1", "user-2"])
        XCTAssertEqual(viewModel.conversations.first?.participantUsernames, ["bob"])
        XCTAssertEqual(viewModel.conversations.first?.updatedAt, DirectMessagesTestJSON.date("2026-01-03T00:00:00Z"))
        XCTAssertEqual(
            try DirectMessagesSurface(viewModel: viewModel, routeMatch: nil)
                .label(for: XCTUnwrap(viewModel.conversations.first)),
            "bob"
        )
    }

    func testRemoveParticipantRefreshesInboxConversationRow() async throws {
        CannedFeedURLProtocol.handlers["/api/v1/my/messages/conversation-1/participants/user-2"] = (
            Data("{}".utf8),
            200
        )
        CannedFeedURLProtocol.handlers["/api/v1/my/messages/conversation-1/participants"] = (
            participantsPage(usernames: ["alice"]),
            200
        )
        CannedFeedURLProtocol.handlers["/api/v1/my/messages/conversation-1"] = (
            conversationEnvelope(
                title: "",
                updatedAt: "2026-01-04T00:00:00Z",
                usernames: nil
            ),
            200
        )
        let viewModel = try DirectMessagesViewModel(client: makeClient(), currentUserId: "user-1")
        viewModel.selectedConversationId = "conversation-1"
        viewModel.participants = [participant(userId: "user-2", username: "bob")]
        viewModel.conversations = [
            conversation(title: "Alice, Bob", updatedAt: "2026-01-01T00:00:00Z", usernames: ["alice", "bob"])
        ]

        await viewModel.removeParticipant(userId: "user-2")

        XCTAssertEqual(CannedFeedURLProtocol.capturedMethods, ["DELETE", "GET", "GET"])
        XCTAssertEqual(CannedFeedURLProtocol.capturedURLs.map(\.path), [
            "/api/v1/my/messages/conversation-1/participants/user-2",
            "/api/v1/my/messages/conversation-1/participants",
            "/api/v1/my/messages/conversation-1"
        ])
        XCTAssertEqual(viewModel.participants.map(\.userId), ["user-1"])
        XCTAssertTrue(viewModel.isOwner)
        XCTAssertNil(viewModel.conversations.first?.participantUsernames)
        XCTAssertEqual(viewModel.conversations.first?.updatedAt, DirectMessagesTestJSON.date("2026-01-04T00:00:00Z"))
        XCTAssertEqual(
            try DirectMessagesSurface(viewModel: viewModel, routeMatch: nil)
                .label(for: XCTUnwrap(viewModel.conversations.first)),
            ""
        )
    }

    private func conversationEnvelope(
        title: String,
        updatedAt: String,
        usernames: [String]?
    ) -> Data {
        let usernamesJSON = usernames.map(DirectMessagesTestJSON.array) ?? "null"
        return Data(
            """
            {
              "conversation": \(conversationJSON(title: title, updatedAt: updatedAt, usernames: usernamesJSON))
            }
            """.utf8
        )
    }

    private func participantsPage(usernames: [String]) -> Data {
        Data(
            """
            {
              "results": [
                \(usernames.enumerated().map { index, username in
                    """
                    {
                      "id": "participant-\(index)",
                      "conversation_id": "conversation-1",
                      "user_id": "\(index == 0 ? "user-1" : "user-\(index + 1)")",
                      "role": "\(index == 0 ? "owner" : "member")",
                      "created_at": "2026-01-01T00:00:00Z",
                      "removed_at": null,
                      "username": "\(username)",
                      "profile_image_id": null
                    }
                    """
                }.joined(separator: ","))
              ],
              "page_info": {
                "has_next_page": false,
                "end_cursor": null,
                "start_cursor": null
              }
            }
            """.utf8
        )
    }

    private func participant(userId: String, username: String) -> ConversationParticipant {
        try! DirectMessagesTestJSON.decode(
            """
            {
              "id": "participant-\(userId)",
              "conversation_id": "conversation-1",
              "user_id": "\(userId)",
              "role": "member",
              "created_at": "2026-01-01T00:00:00Z",
              "removed_at": null,
              "username": "\(username)",
              "profile_image_id": null
            }
            """
        )
    }

    private func conversation(title: String, updatedAt: String, usernames: [String]) -> DirectConversation {
        try! DirectMessagesTestJSON.decode(conversationJSON(
            title: title,
            updatedAt: updatedAt,
            usernames: DirectMessagesTestJSON.array(usernames)
        ))
    }

    private func conversationJSON(title: String, updatedAt: String, usernames: String) -> String {
        """
        {
          "id": "conversation-1",
          "channel_type": "direct",
          "title": "\(title)",
          "created_at": "2026-01-01T00:00:00Z",
          "created_by_id": "user-1",
          "updated_at": "\(updatedAt)",
          "participant_usernames": \(usernames),
          "participant_add_policy": "all_members"
        }
        """
    }
}
