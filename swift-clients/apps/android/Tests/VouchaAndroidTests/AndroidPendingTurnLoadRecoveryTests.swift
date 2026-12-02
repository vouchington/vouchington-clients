import Foundation
@testable import VouchaAndroid
import VouchaCore
import XCTest

@MainActor
final class AndroidPendingTurnLoadRecoveryTests: XCTestCase {
    func testRetryReadsSavedResponseWithoutSubmittingOrDiscardingIt() async throws {
        let fixture = try AndroidTranscriptTestFactory.makeClient()
        defer { AndroidTranscriptURLProtocol.uninstall(host: fixture.host) }
        try AndroidTranscriptTestFactory.enqueueExistingConversation(on: fixture.recorder)
        let owner = AndroidTranscriptTestFactory.pendingOwnerKey("owner-a", client: fixture.client)
        let pending = makePending(conversationID: AndroidTranscriptTestFactory.newConversationID)
        let submissionPath = "/api/v1/conversations/\(pending.conversationID)/client-generated-chat"
        let store = AndroidPendingTurnStoreTestDouble()
        store.records[owner] = [pending.conversationID: pending]
        store.failLoad = true
        let viewModel = makeViewModel(store)

        await viewModel.bindAccount(client: fixture.client, userID: "owner-a")

        XCTAssertEqual(viewModel.chatErrorMessageKey, .nativeSwiftAndroidSavedResponsesUnreadable)
        XCTAssertTrue(viewModel.canRetryPendingTurnLoad)
        XCTAssertTrue(viewModel.canOfferPendingTurnDiscard)
        XCTAssertEqual(viewModel.selectedConversationID, pending.conversationID)
        XCTAssertNil(viewModel.pendingTurnForSelectedConversation)
        XCTAssertTrue(fixture.recorder.requestSnapshot(path: submissionPath).isEmpty)

        store.failLoad = false
        await viewModel.retryPendingTurnLoad()

        XCTAssertNil(viewModel.chatErrorMessageKey)
        XCTAssertFalse(viewModel.canRetryPendingTurnLoad)
        XCTAssertEqual(viewModel.pendingTurnForSelectedConversation, pending)
        XCTAssertTrue(fixture.recorder.requestSnapshot(path: submissionPath).isEmpty)
        XCTAssertTrue(store.discardCalls.isEmpty)
        XCTAssertEqual(store.records[owner]?[pending.conversationID], pending)
    }

    func testUnreadableSavedResponseTakesPriorityOverTranscriptLoadFailure() async throws {
        let fixture = try AndroidTranscriptTestFactory.makeClient()
        defer { AndroidTranscriptURLProtocol.uninstall(host: fixture.host) }
        fixture.recorder.enqueue(path: "/api/v1/my/conversations", statusCode: 503, data: Data())
        let owner = AndroidTranscriptTestFactory.pendingOwnerKey("owner-a", client: fixture.client)
        let pending = makePending(conversationID: "unlisted-conversation")
        let store = AndroidPendingTurnStoreTestDouble()
        store.records[owner] = [pending.conversationID: pending]
        store.failLoad = true
        let viewModel = makeViewModel(store)

        await viewModel.bindAccount(client: fixture.client, userID: "owner-a")

        XCTAssertTrue(viewModel.transcriptLoadFailed)
        XCTAssertTrue(viewModel.canRetryPendingTurnLoad)
        XCTAssertFalse(viewModel.showsTranscriptLoadRetry)

        store.failLoad = false
        await viewModel.retryPendingTurnLoad()

        XCTAssertFalse(viewModel.canRetryPendingTurnLoad)
        XCTAssertTrue(viewModel.showsTranscriptLoadRetry)
        XCTAssertEqual(viewModel.unlistedPendingTurns, [pending])
    }
}

@MainActor
private func makeViewModel(_ store: AndroidPendingTurnStoreTestDouble) -> ViewModel {
    AndroidTranscriptTestFactory.makeViewModel(
        runtime: FakeAICoreRuntime(state: .available), pendingStore: store
    )
}

private func makePending(conversationID: String) -> AndroidPendingChatTurn {
    AndroidPendingChatTurn(
        conversationID: conversationID,
        userMessageID: "saved-question",
        assistantMessageID: "saved-answer",
        userText: "Question", assistantText: "Answer",
        modelProvider: "android_aicore", modelName: nil
    )
}
