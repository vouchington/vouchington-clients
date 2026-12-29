import Foundation
import Observation
import SwiftUI
import ViewInspector
import VouchaCore
@testable import VouchaFeatures
@testable import VouchaModels
import XCTest

@MainActor
private final class CreationReadGate {
    var continuation: CheckedContinuation<RssFeedImportStatus, Never>?
    var waiting: CheckedContinuation<Void, Never>?
    func read() async -> RssFeedImportStatus {
        await withCheckedContinuation { continuation in
            self.continuation = continuation
            waiting?.resume()
            waiting = nil
        }
    }

    func wait() async {
        if continuation != nil { return }
        await withCheckedContinuation { waiting = $0 }
    }

    func release() {
        continuation?.resume(returning: .init(import: .fixture(
            id: "id", totalRows: 1, completedRows: 1, failedRows: 0, pendingRows: 0,
            completedAt: nil, createdAt: Date()
        ), rows: [.fixture(input: "feed", status: .sourceCreated, entityId: "feed")]))
        continuation = nil
    }
}

private actor SubmittedURLRecorder {
    var urls: [String] = []
    func record(_ url: String) {
        urls.append(url)
    }
}

@MainActor
final class SourceCreationViewTests: XCTestCase {
    func testRejectedAddressExplainsFailureWithoutOpeningOrRetrying() async throws {
        let url = "https://example.com/feed"
        let model = try SourceCreationViewModel(service: .init(
            create: { submitted in
                XCTAssertEqual(submitted, url)
                return .init(import: .fixture(
                    id: "id", totalRows: 1, completedRows: 0, failedRows: 0, pendingRows: 1,
                    completedAt: nil, createdAt: Date()
                ), statusUrl: "/api/v1/my/import/rss-feeds/id")
            },
            status: { _ in .init(import: .fixture(
                id: "id", totalRows: 1, completedRows: 0, failedRows: 1, pendingRows: 0,
                completedAt: Date(), createdAt: Date()
            ), rows: [.fixture(input: url, status: .error, error: "raw", errorCode: .invalidURL)]) },
            topic: { _ in XCTFail("Unexpected lookup")
                return nil
            }
        ), baseURL: XCTUnwrap(URL(string: "https://example.com")), identity: { "a" }, delay: {})
        let view = SourceCreationView(model: model, navigate: { _ in XCTFail() }, close: {})
        try view.inspect().find(ViewType.TextField.self).setInput(url)
        await model.create()
        XCTAssertNoThrow(try view.inspect().find(text: "Failed: This is not a valid web address."))
        XCTAssertTrue(try view.inspect().find(button: "Create").isDisabled())
        XCTAssertThrowsError(try view.inspect().find(button: "Try status again"))
        XCTAssertNil(model.currentDestination)
    }

    func testCreateInvalidUrlRejectionExplainsFailureAndAllowsCorrection() async throws {
        let recorder = SubmittedURLRecorder()
        let badURL = "https://example.com/feed#x"
        let goodURL = "https://example.com/feed"
        let model = try SourceCreationViewModel(service: .init(
            create: { submitted in
                await recorder.record(submitted)
                if submitted == badURL {
                    throw VouchaError.apiMessage(
                        statusCode: 422,
                        preconditionCode: "INVALID_URL",
                        message: "raw server detail"
                    )
                }
                return .init(import: .fixture(
                    id: "id", totalRows: 1, completedRows: 0, failedRows: 0, pendingRows: 1,
                    completedAt: nil, createdAt: Date()
                ), statusUrl: "/api/v1/my/import/rss-feeds/id")
            },
            status: { _ in .init(import: .fixture(
                id: "id", totalRows: 1, completedRows: 1, failedRows: 0, pendingRows: 0,
                completedAt: Date(), createdAt: Date()
            ), rows: [.fixture(input: goodURL, status: .sourceCreated, entityId: "feed")]) },
            topic: { _ in "topic" }
        ), baseURL: XCTUnwrap(URL(string: "https://example.com")), identity: { "a" }, delay: {})
        let view = SourceCreationView(model: model, navigate: { _ in XCTFail() }, close: {})
        try view.inspect().find(ViewType.TextField.self).setInput(badURL)
        await model.create()
        XCTAssertNoThrow(try view.inspect().find(text: "This is not a valid web address."))
        XCTAssertThrowsError(try view.inspect().find(text: "raw server detail"))
        XCTAssertFalse(try view.inspect().find(button: "Create").isDisabled())
        XCTAssertThrowsError(try view.inspect().find(button: "Try status again"))
        XCTAssertFalse(model.submitted)
        XCTAssertFalse(model.isTerminal)
        XCTAssertNil(model.currentDestination)
        try view.inspect().find(ViewType.TextField.self).setInput(goodURL)
        await model.create()
        XCTAssertNoThrow(try view.inspect().find(text: "Source created"))
        XCTAssertEqual(model.currentDestination, "/source/topic")
        let submittedURLs = await recorder.urls
        XCTAssertEqual(submittedURLs, [badURL, goodURL])
    }

    func testRenderedCreateProgressStopAndRetryControls() async throws {
        let gate = CreationReadGate()
        let accepted = RssFeedImportSubmission(import: .fixture(
            id: "id", totalRows: 1, completedRows: 0, failedRows: 0, pendingRows: 1,
            completedAt: nil, createdAt: Date()
        ), statusUrl: "/api/v1/my/import/rss-feeds/id")
        let model = try SourceCreationViewModel(
            service: .init(
                create: { _ in accepted },
                status: { _ in await gate.read() },
                topic: { _ in "topic" }
            ),
            baseURL: XCTUnwrap(URL(string: "https://example.com")),
            identity: { "a" },
            delay: {}
        )
        let view = SourceCreationView(model: model, navigate: { _ in }, close: {})
        try view.inspect().find(ViewType.TextField.self).setInput("https://example.com/feed")
        try view.inspect().find(button: "Create").tap()
        await gate.wait()
        XCTAssertNoThrow(try view.inspect().find(ViewType.ProgressView.self))
        try view.inspect().find(button: "Stop monitoring").tap()
        gate.release()
        try view.inspect().find(button: "Try status again").tap()
        await gate.wait()
        XCTAssertTrue(model.isWorking)
        gate.release()
        // The operation completion is observed through its own task, without a clock delay.
        for _ in 0 ..< 100 where model.isWorking {
            await Task.yield()
        }
        XCTAssertEqual(model.destination, "/source/topic")
        try view.inspect().form().callOnDisappear()
        XCTAssertFalse(model.isWorking)
    }

    func testIdentityResetClearsAppliedStateAndRejectsOlderOperation() async throws {
        let gate = CreationReadGate()
        var account = "a"
        let model = try SourceCreationViewModel(service: .init(
            create: { _ in .init(
                import: .fixture(
                    id: "id",
                    totalRows: 1,
                    completedRows: 0,
                    failedRows: 0,
                    pendingRows: 1,
                    completedAt: nil,
                    createdAt: Date()
                ),
                statusUrl: "/api/v1/my/import/rss-feeds/id"
            ) },
            status: { _ in await gate.read() }, topic: { _ in "topic" }
        ), baseURL: XCTUnwrap(URL(string: "https://example.com")), identity: { account }, delay: {})
        model.url = "https://example.com/feed"
        let old = Task { await model.create() }
        await gate.wait()
        account = "b"
        model.reset()
        gate.release()
        await old.value
        XCTAssertNil(model.importId)
        XCTAssertNil(model.message)
        XCTAssertNil(model.result)
        XCTAssertNil(model.destination)
        XCTAssertFalse(model.submitted)
        XCTAssertFalse(model.isTerminal)
        XCTAssertEqual(model.url, "")
    }
}
