import VouchaTestSupport
import XCTest

final class WaitForEventTests: XCTestCase {
    func testThrowsNamingTheEventThatNeverComes() async {
        do {
            try await waitForEvent("a reply nobody sends", within: .milliseconds(50)) { false }
            XCTFail("The wait must not return without its event")
        } catch {
            let message = "Timed out after 0.05 seconds waiting for a reply nobody sends"
            XCTAssertEqual("\(error)", message)
            // XCTest on Apple platforms reports a thrown error by its localized description.
            XCTAssertEqual(error.localizedDescription, message)
        }
    }

    @MainActor
    func testReturnsWhenWorkOffTheCallersActorBringsAboutTheEvent() async throws {
        let reply = Reply()
        let sender = Task.detached {
            try await Task.sleep(for: .milliseconds(20))
            await reply.send()
        }

        try await waitForEvent("the detached reply") { await reply.wasSent }

        try await sender.value
    }

    @MainActor
    func testLetsWorkQueuedOnTheCallersActorRun() async throws {
        var happened = false
        Task { happened = true }

        try await waitForEvent("work queued on the main actor") { happened }
    }

    func testReadsTheStateOfTheActorItIsCalledOn() async throws {
        let reply = Reply()
        Task { await reply.send() }

        try await reply.waitUntilSent()
    }
}

private actor Reply {
    private(set) var wasSent = false

    func send() {
        wasSent = true
    }

    func waitUntilSent() async throws {
        try await waitForEvent("this actor's reply") { wasSent }
    }
}
