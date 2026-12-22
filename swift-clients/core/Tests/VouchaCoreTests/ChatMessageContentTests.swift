import Foundation
@testable import VouchaModels
import XCTest

final class ChatMessageContentTests: XCTestCase {
    func testChatMessageContentDecodesStringContent() throws {
        let decoder = JSONDecoder()
        decoder.keyDecodingStrategy = .convertFromSnakeCase
        decoder.dateDecodingStrategy = .iso8601
        let message = try decoder.decode(
            ChatMessage.self,
            from: Data(
                #"{"id":"message-1","conversation_id":"conversation-1","created_at":"2026-01-01T00:00:00Z","created_by_id":"user-1","updated_at":"2026-01-01T00:00:00Z","updated_by_id":null,"deleted_at":null,"deleted_by_id":null,"content":"plain text"}"#
                    .utf8
            )
        )

        XCTAssertEqual(message.content.role, "message")
        XCTAssertEqual(message.content.content, "plain text")
        XCTAssertEqual(message.content.displayText, "plain text")
        XCTAssertNil(message.content.error)
    }
}
