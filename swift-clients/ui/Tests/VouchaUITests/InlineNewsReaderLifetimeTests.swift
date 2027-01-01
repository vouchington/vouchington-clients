import Foundation
@testable import VouchaFeatures
import XCTest

@MainActor
final class InlineNewsReaderLifetimeTests: NativeRouteSurfaceViewModelTestCase {
    func testLateUndoOnlySuppressesTheReaderThatIssuedIt() async throws {
        let path = "/api/v1/bookmarks/rss_feed_item/a/read"
        CannedFeedURLProtocol.handlers["/api/v1/my/identity"] = (
            PrivateUserTestFixture.identityEnvelope(id: "reader"),
            200
        )
        CannedFeedURLProtocol.handlers[path] = (Data(), 204)
        CannedFeedURLProtocol.handlers["/api/v1/bookmarks/batch"] = (Data(#"{"entity_ids":["a"]}"#.utf8), 200)
        for reopenFirst in [false, true] {
            let reader = try InlineNewsReader(client: makeClient(), viewer: "reader")
            reader.receive(limit: 3, bookmarks: ["a": ["read": true]])
            await reader.enable()
            CannedFeedURLProtocol.suspendResponse(path: path)
            defer { CannedFeedURLProtocol.releaseResponse(path: path) }
            let barrier = CannedFeedURLProtocol.requestBarrier(path: path, method: "DELETE")
            let undo = Task { await reader.markUnread("a") }
            _ = try await barrier.wait()
            reader.close()
            if reopenFirst { await reader.enable() }
            CannedFeedURLProtocol.releaseResponse(path: path)
            await undo.value
            if !reopenFirst { await reader.enable() }
            XCTAssertFalse(reader.read.contains("a"))
            reader.passed("a")
            await reader.flush()?.value
            XCTAssertTrue(reader.read.contains("a"))
        }
    }
}
