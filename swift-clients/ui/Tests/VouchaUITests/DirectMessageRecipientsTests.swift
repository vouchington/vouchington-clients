import Foundation
import Observation
import ViewInspector
@testable import VouchaFeatures
import VouchaLocalization
@testable import VouchaModels
import XCTest

@MainActor
final class DirectMessageRecipientsTests: NativeRouteSurfaceViewModelTestCase {
    private let path = "/api/v1/my/messages/conversation-1"

    func testConflictShowsCurrentGroupAndKeepsDraftUntilAnotherSend() async throws {
        let model = try makeThread()
        let screen = DirectMessagesSurface(
            viewModel: model,
            routeMatch: nil,
            initialMessageText: "Private",
            initialSelectedConversationId: "conversation-1"
        )
        CannedFeedURLProtocol.handlers["\(path)/messages"] = (Data("{}".utf8), 412)
        CannedFeedURLProtocol.handlers["\(path)/participants"] = (changedRoster, 200)

        let reviewed = expectation(description: "Recipient review presented after a rejected send")
        withObservationTracking { _ = model.participantNotice } onChange: { reviewed.fulfill() }
        try screen.inspect().find(button: "Send").tap()
        let timeout: TimeInterval = 5
        await fulfillment(of: [reviewed], timeout: timeout)
        XCTAssertTrue(model.messages.isEmpty)
        XCTAssertEqual(screen.composeState.messageText(for: "conversation-1"), "Private")
        XCTAssertEqual(model.participantNotice, .sharedRequestErrorParticipantChanged)
        XCTAssertNoThrow(try screen.recipientReview.inspect().find(text: "@cam"))
        XCTAssertEqual(try submittedGroups(), [["user-2"]])

        _ = await model.sendMessage(text: "Private")
        XCTAssertEqual(try submittedGroups(), [["user-2"], ["user-2", "user-3"]])
    }

    func testFailedRecipientCheckBlocksSendingUntilRosterCanBeRead() async throws {
        let model = try makeThread()
        CannedFeedURLProtocol.handlers["\(path)/messages"] = (Data("{}".utf8), 412)
        CannedFeedURLProtocol.handlers["\(path)/participants"] = (Data("{}".utf8), 500)
        _ = await model.sendMessage(text: "Private")
        XCTAssertEqual(model.participantNotice, .sharedRequestErrorParticipantRefresh)
        _ = await model.sendMessage(text: "Private")
        CannedFeedURLProtocol.handlers["\(path)/participants"] = (changedRoster, 200)
        await model.retryParticipants()
        XCTAssertEqual(model.recipientIds, ["user-2", "user-3"])
        XCTAssertEqual(model.participantNotice, .sharedRequestErrorParticipantChanged)
        XCTAssertEqual(try submittedGroups(), [["user-2"]])
    }

    func testAddRestrictionsExplainTheRefusalAndRefreshExistingGroup() async throws {
        let model = try makeThread()
        CannedFeedURLProtocol.handlers["\(path)/participants"] = (changedRoster, 200)
        for (code, key): (String, UiMessageKey) in [
            ("CONVERSATION_PARTICIPANT_LIMIT", .sharedRequestErrorParticipantLimit),
            ("CONVERSATION_PARTICIPANT_BLOCKED", .sharedRequestErrorParticipantBlocked),
            ("CONVERSATION_MESSAGES_REFUSED", .sharedRequestErrorParticipantRefused)
        ] {
            CannedFeedURLProtocol.requestHandlers["POST \(path)/participants"] = (
                Data(#"{"code":"\#(code)"}"#.utf8), 403
            )
            await model.addParticipant(userId: "user-4")
            XCTAssertEqual(model.participantNotice, key)
            XCTAssertEqual(model.recipientIds, ["user-2", "user-3"])
        }
    }

    func testConfirmedReplyRetriesOnlyTheLatestPage() async throws {
        let model = try makeThread()
        let screen = DirectMessagesSurface(viewModel: model, routeMatch: nil)
        let mine = #"{"id":"mine","conversation_id":"conversation-1","created_by_id":"user-1","body_text":"Hello","created_at":"2026-01-01T00:00:00Z","updated_at":"2026-01-01T00:00:00Z"}"#
        CannedFeedURLProtocol.requestHandlers["POST \(path)/messages"] = (
            Data(#"{"message":\#(mine)}"#.utf8), 200
        )
        CannedFeedURLProtocol.handlers["\(path)/messages"] = (Data("{}".utf8), 500)
        let sent = await model.sendMessage(text: "Hello")
        XCTAssertTrue(sent)
        XCTAssertEqual(model.messages.map(\.id), ["mine"])
        XCTAssertNoThrow(try screen.threadRefreshNotice.inspect().find(text: "Could not load the latest messages."))

        let incoming = mine.replacingOccurrences(of: "mine", with: "incoming")
        CannedFeedURLProtocol.handlers["\(path)/messages"] = (
            Data("""
            {"results":[\(incoming),\(mine)],"page_info":{"has_next_page":true,"end_cursor":"older"}}
            """.utf8), 200
        )
        let refreshed = expectation(description: "Latest page applied")
        withObservationTracking { _ = model.messages } onChange: { refreshed.fulfill() }
        try screen.threadRefreshNotice.inspect().find(button: "Try Again").tap()
        let timeout: TimeInterval = 5
        await fulfillment(of: [refreshed], timeout: timeout)
        XCTAssertEqual(model.messages.map(\.id), ["incoming", "mine"])
        XCTAssertFalse(model.needsThreadRefresh)
        await model.loadMoreMessages()
        let requests = zip(CannedFeedURLProtocol.capturedMethods, CannedFeedURLProtocol.capturedURLs)
            .filter { $1.path == "\(path)/messages" }
        XCTAssertEqual(requests.map(\.0), ["POST", "GET", "GET", "GET"])
        XCTAssertEqual(requests.map { $1.query?.contains("consistency=primary") == true }, [false, true, true, false])
        XCTAssertTrue(try XCTUnwrap(requests.last?.1.query).contains("after=older"))
    }

    private func makeThread() throws -> DirectMessagesViewModel {
        let model = try DirectMessagesViewModel(client: makeClient(), currentUserId: "user-1")
        model.selectedConversationId = "conversation-1"
        let response: ConversationParticipantResponse = try DirectMessagesTestJSON.decode(
            String(decoding: DirectMessagesTestJSON.participantAdded, as: UTF8.self)
        )
        model.participants = response.participants
        return model
    }

    private var changedRoster: Data {
        let rows = ["alice", "bob", "cam"].enumerated().map { index, name in
            """
            {"id":"p\(index)","conversation_id":"conversation-1","user_id":"user-\(index + 1)",
             "username":"\(name)","role":"member","created_at":"2026-01-01T00:00:00Z"}
            """
        }
        return Data("""
        {"results":[\(rows.joined(separator: ","))],"page_info":{"has_next_page":false}}
        """.utf8)
    }

    private func submittedGroups() throws -> [[String]] {
        try CannedFeedURLProtocol.capturedRequests.filter { $0.method == "POST" }.map { request in
            struct Payload: Decodable {
                let text: String
                let expectedRecipientIds: [String]
            }
            let body: Payload = try DirectMessagesTestJSON.decode(XCTUnwrap(request.body))
            XCTAssertEqual(body.text, "Private")
            return body.expectedRecipientIds
        }
    }
}
