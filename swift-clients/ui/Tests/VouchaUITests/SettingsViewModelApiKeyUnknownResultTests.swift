import Foundation
#if canImport(FoundationNetworking)
    import FoundationNetworking
#endif
@testable import VouchaFeatures
import VouchaLocalization
import XCTest

extension SettingsViewModelApiKeyConfirmationTests {
    private static let listPath = "/api/v1/my/api-keys"

    private var unknownResult: UiVerbatimText {
        .message(.nativeApiKeysResultUnknown)
    }

    func testAnInterruptedRequestSaysTheResultIsUnknownAndReadsTheList() async throws {
        for action in Action.allCases {
            for code in [URLError.Code.networkConnectionLost, .timedOut, .cancelled] {
                let model = try await makeReadyModel()
                CannedFeedURLProtocol.errors[action.path] = URLError(code)

                try await confirmAndWait(action, model)

                XCTAssertEqual(model.statusMessage, unknownResult, "\(action) \(code)")
                XCTAssertNil(model.latestRawAPIKey)
                XCTAssertEqual(listReadsAfterIssue(action), 1, "\(action) \(code)")
            }
        }
    }

    func testAServerErrorOrAnUnreadableSuccessSaysTheResultIsUnknown() async throws {
        for action in Action.allCases {
            for (body, status) in [("{}", 500), ("{}", 503), ("not json", 201), ("{}", 201)] {
                let model = try await makeReadyModel()
                CannedFeedURLProtocol.requestHandlers["POST \(action.path)"] = (Data(body.utf8), status)

                try await confirmAndWait(action, model)

                XCTAssertEqual(model.statusMessage, unknownResult, "\(action) \(status) \(body)")
                XCTAssertNil(model.latestRawAPIKey)
                XCTAssertEqual(listReadsAfterIssue(action), 1)
            }
        }
    }

    func testARefusalKeepsItsOwnError() async throws {
        for action in Action.allCases {
            let model = try await makeReadyModel()
            CannedFeedURLProtocol.requestHandlers["POST \(action.path)"] = (Data("{}".utf8), 400)

            try await confirmAndWait(action, model)

            XCTAssertEqual(model.statusMessage, .verbatim("An error occurred."), "\(action)")
        }
    }

    func testARequestThatNeverReachedTheServerKeepsItsOwnError() async throws {
        for action in Action.allCases {
            let model = try await makeReadyModel()
            CannedFeedURLProtocol.errors[action.path] = URLError(.cannotConnectToHost)

            try await confirmAndWait(action, model)

            XCTAssertNotNil(model.statusMessage)
            XCTAssertNotEqual(model.statusMessage, unknownResult, "\(action)")
        }
    }

    func testAFailedListReadKeepsTheUnknownResultText() async throws {
        for status in [500, 401] {
            for action in Action.allCases {
                let model = try await makeReadyModel()
                CannedFeedURLProtocol.requestHandlers["POST \(action.path)"] = (Data("{}".utf8), 502)
                CannedFeedURLProtocol.requestHandlers["GET \(Self.listPath)"] = (Data("{}".utf8), status)

                try await confirmAndWait(action, model)

                XCTAssertEqual(model.statusMessage, unknownResult, "\(action) \(status)")
                XCTAssertEqual(listReadsAfterIssue(action), 1)
            }
        }
    }

    private func confirmAndWait(_ action: Action, _ model: SettingsViewModel) async throws {
        let running = await startConfirmed(model) { await action.perform(model) }
        await running.value
    }

    private func listReadsAfterIssue(_ action: Action) -> Int {
        let requests = CannedFeedURLProtocol.capturedRequests
        guard let issued = requests.last(where: { $0.method == "POST" && $0.url.path == action.path }) else {
            return 0
        }
        return requests.count(where: { isListRead($0) && $0.sequence > issued.sequence })
    }
}
