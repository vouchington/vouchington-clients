import Foundation
import ViewInspector
import VouchaAPI
import VouchaCore
@testable import VouchaFeatures
import XCTest

@MainActor
final class NotificationPollingLifecycleTests: XCTestCase {
    func testEachAppearanceStartsOneUnreadRequestAndLeavingCancelsIt() async throws {
        CannedFeedURLProtocol.reset()
        defer {
            CannedFeedURLProtocol.reset()
            HeldUnreadPoll.observe(nil)
        }
        let config = try AppConfig(baseURL: XCTUnwrap(URL(string: "http://localhost:2999")))
        let client = APIClient(
            config: config,
            cookieStorage: HTTPCookieStorage(),
            protocolClasses: [HeldUnreadPoll.self, CannedFeedURLProtocol.self]
        )
        CannedFeedURLProtocol.handlers["/api/v1/my/notifications"] = (
            Data(#"{"results":[],"page_info":{"has_next_page":false},"notifications":{}}"#.utf8), 200
        )
        let screen = NotificationsListView(viewModel: NotificationsListViewModel(client: client))
        for visit in 1 ... 2 {
            let started = expectation(description: "Unread request for visit \(visit)")
            let stopped = expectation(description: "Cancelled unread request for visit \(visit)")
            HeldUnreadPoll.observe((started, stopped))
            try await ViewHosting.host(screen) {
                await fulfillment(of: [started], timeout: 5)
                XCTAssertEqual(HeldUnreadPoll.requestCount, visit)
                XCTAssertEqual(HeldUnreadPoll.stoppedCount, visit - 1)
            }
            await fulfillment(of: [stopped], timeout: 5)
            XCTAssertEqual(HeldUnreadPoll.requestCount, visit)
        }
    }
}

/// Leave the response outstanding so only URLSession cancellation can stop it.
private final class HeldUnreadPoll: URLProtocol {
    typealias Observation = (started: XCTestExpectation, stopped: XCTestExpectation)

    private static let lock = NSLock()
    private static var observation: Observation?
    private static var requests = 0
    private static var stops = 0
    private var cancellation: XCTestExpectation?

    static var requestCount: Int {
        lock.withLock { requests }
    }

    static var stoppedCount: Int {
        lock.withLock { stops }
    }

    static func observe(_ next: Observation?) {
        lock.withLock {
            observation = next
            if next == nil {
                requests = 0
                stops = 0
            }
        }
    }

    override class func canInit(with request: URLRequest) -> Bool {
        request.url?.path == "/api/v1/my/notifications/unread"
    }

    override class func canonicalRequest(for request: URLRequest) -> URLRequest {
        request
    }

    override func startLoading() {
        Self.lock.withLock {
            Self.requests += 1
            cancellation = Self.observation?.stopped
            Self.observation?.started.fulfill()
            Self.observation = nil
        }
    }

    override func stopLoading() {
        Self.lock.withLock {
            guard let cancellation else { return }
            Self.stops += 1
            cancellation.fulfill()
            self.cancellation = nil
        }
    }
}
