import Foundation
import ViewInspector
@testable import VouchaFeatures
import XCTest

@MainActor
extension NativeRouteSurfaceViewModelTests {
    func testTopicPreviewsResolveWithinEachSectionUsingTheLoadedTopicId() async throws {
        let previewPath = "/api/v1/topics/topic-3/relation-previews"
        CannedFeedURLProtocol.handlers["/api/v1/topics/travel"] = (
            Data(#"{"topic":{"id":"topic-3","slug":"travel","name":"Travel"}}"#.utf8), 200
        )
        CannedFeedURLProtocol.handlers[previewPath] = (ApiFixtureLoader.data("native.topics.relation-previews"), 200)
        let match = try XCTUnwrap(NativeRouteCatalog.matchingRoute(for: "/topic/travel")?.match)
        let model = try NativeRouteSurfaceViewModel(
            entry: entry(for: .topicDetail), client: makeClient(), routeMatch: match
        )
        await model.load()
        let finance = try XCTUnwrap(model.rows.first { $0.title == "Finance" })
        let budgeting = try XCTUnwrap(model.rows.first { $0.title == "Budgeting" })
        XCTAssertEqual(finance.targetPath, "/topic/finance")
        XCTAssertEqual(budgeting.targetPath, "/topic/budgeting")
        XCTAssertNotEqual(finance.id, budgeting.id)
        var paths: [String] = []
        let screen = try NativeDetailSurface(
            entry: entry(for: .topicDetail), viewModel: model, onNavigate: { paths.append($0) }
        )
        let buttons = try screen.inspect().findAll(ViewType.Button.self)
        for name in ["Finance", "Budgeting"] {
            try XCTUnwrap(buttons.first { (try? $0.labelView().find(text: name)) != nil }).tap()
        }
        XCTAssertEqual(paths, ["/topic/finance", "/topic/budgeting"])
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(previewPath), 1)

        CannedFeedURLProtocol.handlers[previewPath] = (Data(), 503)
        let rows = try await model.loadEntityRows(for: .topicDetail, client: makeClient())
        XCTAssertEqual(rows.first?.title, "Travel")
        XCTAssertFalse(rows.contains { $0.title == "Finance" })
    }
}
