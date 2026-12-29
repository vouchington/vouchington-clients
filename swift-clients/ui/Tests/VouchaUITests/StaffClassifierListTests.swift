import SwiftUI
import ViewInspector
import VouchaAPI
@testable import VouchaFeatures
import VouchaLocalization
import XCTest

@MainActor
final class StaffClassifierListTests: NativeRouteSurfaceViewModelTestCase {
    private let path = "/api/v1/admin/classifiers"

    func testAppealsShowsClassifiersOnlyToSignedInStaff() throws {
        for staff in [true, false] {
            let surface = try ModerationAppealsSurface(
                client: makeClient(), isSignedIn: true, isAdministrator: false, isSiteModerator: staff
            )
            let buttons = try surface.inspect().findAll(StaffClassifierButton.self)
            XCTAssertEqual(buttons.count, staff ? 1 : 0)
            if let button = buttons.first {
                try button.find(button: "Classifier").tap()
            }
        }
    }

    func testListPaginatesRetriesAndClearsOnSessionChange() async throws {
        let client = try makeClient()
        let model = StaffClassifierListModel(client: client)
        let view = StaffClassifierList(model: model)
        let fixture = ApiFixtureLoader.data("engineering.admin.classifiers.list")
        let first = String(decoding: fixture, as: UTF8.self)
            .replacingOccurrences(of: "\"has_next_page\": false", with: "\"has_next_page\": true")
        CannedFeedURLProtocol.handlers[path] = (Data(first.utf8), 200)
        await model.load()
        XCTAssertNoThrow(try view.inspect().find(text: "fixture-model"))
        XCTAssertEqual(model.page.endCursor, "fixture-admin-classifier-end-cursor")
        CannedFeedURLProtocol.handlers[path] = (Data(), 503)
        await model.load()
        XCTAssertNotNil(model.page.lastError)
        XCTAssertEqual(model.page.items.count, 1)
        let next = """
        {"results":[{"id":"second","slug":"new-topic","primitive":"choice","candidate_kind":"topic",
        "active_prompt_version":null}],"page_info":{"has_next_page":false}}
        """
        CannedFeedURLProtocol.handlers[path] = (Data(next.utf8), 200)
        await model.load()
        XCTAssertEqual(model.page.items.map(\.slug), ["post-topic", "new-topic"])
        XCTAssertNoThrow(try view.inspect().find(text: "No active prompt for this classifier."))
        let requests = CannedFeedURLProtocol.capturedURLs.filter { $0.path == path }
        XCTAssertEqual(requests.count, 3)
        for url in requests.dropFirst() {
            let query = URLComponents(url: url, resolvingAgainstBaseURL: false)?.queryItems
            XCTAssertEqual(query?.first { $0.name == "after" }?.value, "fixture-admin-classifier-end-cursor")
        }
        client.fenceSessionRequests()
        await model.load()
        XCTAssertTrue(model.page.items.isEmpty)
    }
}
