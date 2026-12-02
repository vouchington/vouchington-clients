import Foundation
import XCTest

/// Covers `CannedFeedURLProtocol.waitForSuspendedResponse`, the signal-based replacement for
/// yield-polling `hasSuspendedResponse`.
final class CannedFeedURLProtocolSuspendedWaitTests: XCTestCase {
    private let path = "/canned-feed-url-protocol-suspended-wait-test"

    override func setUp() {
        super.setUp()
        CannedFeedURLProtocol.reset()
    }

    override func tearDown() {
        CannedFeedURLProtocol.reset()
        super.tearDown()
    }

    func testWaitResumesWhenAResponseIsSuspendedAfterTheWaitBegan() async throws {
        CannedFeedURLProtocol.suspendResponse(path: path)
        let waiter = Task { await CannedFeedURLProtocol.waitForSuspendedResponse(path: path) }
        try startLoading()
        let suspended = await waiter.value
        XCTAssertTrue(suspended)
    }

    func testWaitReturnsImmediatelyWhenAResponseIsAlreadySuspended() async throws {
        CannedFeedURLProtocol.suspendResponse(path: path)
        try startLoading()
        // Wait until the response is known to be parked, so the next call cannot race `startLoading()`.
        let parked = await CannedFeedURLProtocol.waitForSuspendedResponse(path: path)
        XCTAssertTrue(parked)
        // The response is already suspended, so this must take the early-return branch: a 1ms timeout
        // would expire and return false if the call parked instead.
        let suspended = await CannedFeedURLProtocol.waitForSuspendedResponse(
            path: path,
            timeout: .milliseconds(1)
        )
        XCTAssertTrue(suspended)
    }

    func testWaitHonorsMinimumCount() async throws {
        CannedFeedURLProtocol.suspendResponse(path: path)
        let waiter = Task { await CannedFeedURLProtocol.waitForSuspendedResponse(path: path, minimumCount: 2) }
        try startLoading()
        try startLoading()
        let suspended = await waiter.value
        XCTAssertTrue(suspended)
    }

    func testWaitTimesOutWhenNothingIsSuspended() async {
        let suspended = await CannedFeedURLProtocol.waitForSuspendedResponse(
            path: path,
            timeout: .milliseconds(20)
        )
        XCTAssertFalse(suspended)
    }

    /// Sends a request through a real `URLSession` so `startLoading()` runs on URL loading's own
    /// schedule, as it does for the view-model tests that wait on a suspended response.
    private func startLoading() throws {
        let url = try XCTUnwrap(URL(string: "http://localhost:2999\(path)"))
        let configuration = URLSessionConfiguration.ephemeral
        configuration.protocolClasses = [CannedFeedURLProtocol.self]
        let session = URLSession(configuration: configuration)
        addTeardownBlock { session.invalidateAndCancel() }
        session.dataTask(with: url).resume()
    }
}
