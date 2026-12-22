import Foundation
@testable import VouchaAPI
import XCTest

@MainActor
final class LandingPageAnalyticsPollingTests: XCTestCase {
    func testStopsAsSoonAsTheRefetchIsNoLongerPending() async {
        let sleeps = RecordedSleeps()
        var answers = [true, true, false]

        let outcome = await polling(sleeps).run { answers.removeFirst() }

        XCTAssertEqual(outcome, .finished)
        XCTAssertEqual(sleeps.values, [.seconds(2), .seconds(4), .seconds(8)])
        XCTAssertTrue(answers.isEmpty)
    }

    func testGivesUpAfterTheLastDelay() async {
        let sleeps = RecordedSleeps()
        var refetches = 0

        let outcome = await polling(sleeps).run {
            refetches += 1
            XCTAssertEqual(sleeps.values.count, refetches, "each refetch waits first")
            return true
        }

        XCTAssertEqual(outcome, .gaveUp)
        XCTAssertEqual(refetches, 6)
        XCTAssertEqual(sleeps.values, [2, 4, 8, 16, 30, 30].map { Duration.seconds($0) })
    }

    func testCancellationDuringTheWaitSkipsTheRefetch() async {
        let polling = LandingPageAnalyticsPolling { _ in throw CancellationError() }

        let outcome = await polling.run {
            XCTFail("A cancelled wait must not refetch")
            return false
        }

        XCTAssertEqual(outcome, .cancelled)
    }

    func testCancellationDuringTheRefetchStopsTheSequence() async {
        let sleeps = RecordedSleeps()
        let polling = polling(sleeps)
        let task = Task { @MainActor in
            await polling.run {
                withUnsafeCurrentTask { $0?.cancel() }
                return true
            }
        }

        let outcome = await task.value

        XCTAssertEqual(outcome, .cancelled)
        XCTAssertEqual(sleeps.values, [.seconds(2)])
    }

    func testPendingIsDecidedByStatusAloneEvenWithSignups() throws {
        let pending = try decodeAnalytics(status: "pending", signups: 4)
        let ready = try decodeAnalytics(status: "ready", signups: 0)

        XCTAssertTrue(pending.isPending)
        XCTAssertFalse(ready.isPending)
    }

    private func polling(_ sleeps: RecordedSleeps) -> LandingPageAnalyticsPolling {
        LandingPageAnalyticsPolling { await sleeps.record($0) }
    }

    private func decodeAnalytics(status: String, signups: Int) throws -> LandingPageAnalytics {
        try makeVouchaDecoder().decode(
            LandingPageAnalyticsResponse.self,
            from: Data("""
            {"analytics":{"status":"\(status)","computed_at":null,"total_visits":0,"total_clicks":0,
            "unique_visitors":0,"ctr":0,"item_clicks":[],"daily_stats":[],"utm_sources":[],
            "conversion_funnel":{"total_visits":0,"total_clicks":0,"total_signups":\(signups),
            "visit_to_click_rate":0}}}
            """.utf8)
        ).analytics
    }
}

@MainActor
private final class RecordedSleeps {
    private(set) var values: [Duration] = []

    func record(_ duration: Duration) {
        values.append(duration)
    }
}
