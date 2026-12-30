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
        CannedFeedURLProtocol.suspendResponse(path: previewPath)
        async let loading: Void = model.load()
        let suspended = await ModerationAppealsTestSupport.waitForSuspendedCannedFeedResponse(path: previewPath)
        XCTAssertTrue(suspended)
        XCTAssertEqual(model.rows.first?.title, "Travel")
        if case .loaded = model.state {} else { XCTFail("A slow preview blocked the main topic") }
        CannedFeedURLProtocol.releaseResponse(path: previewPath)
        await loading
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
        let failed = try NativeRouteSurfaceViewModel(
            entry: entry(for: .topicDetail), client: makeClient(), routeMatch: match
        )
        await failed.load()
        XCTAssertEqual(failed.rows.first?.title, "Travel")
        XCTAssertFalse(failed.rows.contains { $0.title == "Finance" })
    }

    func testLatePreviewsCannotAppendAfterAnotherLoadStarts() async throws {
        let path = "/api/v1/topics/topic-3/relation-previews"
        CannedFeedURLProtocol.handlers["/api/v1/topics/travel"] = (
            Data(#"{"topic":{"id":"topic-3","slug":"travel","name":"Travel"}}"#.utf8), 200
        )
        CannedFeedURLProtocol.handlers[path] = (ApiFixtureLoader.data("native.topics.relation-previews"), 200)
        CannedFeedURLProtocol.suspendResponse(path: path)
        let match = try XCTUnwrap(NativeRouteCatalog.matchingRoute(for: "/topic/travel")?.match)
        let model = try NativeRouteSurfaceViewModel(
            entry: entry(for: .topicDetail), client: makeClient(), routeMatch: match
        )
        async let loading: Void = model.load()
        let suspended = await ModerationAppealsTestSupport.waitForSuspendedCannedFeedResponse(path: path)
        XCTAssertTrue(suspended)
        model.state = .idle
        CannedFeedURLProtocol.handlers["/api/v1/topics/travel"] = (
            Data(#"{"topic":{"id":"topic-4","slug":"travel","name":"Updated"}}"#.utf8), 200
        )
        CannedFeedURLProtocol.handlers["/api/v1/topics/topic-4/relation-previews"] = (Data("{}".utf8), 200)
        await model.load()
        CannedFeedURLProtocol.releaseResponse(path: path)
        await loading
        XCTAssertEqual(model.rows.first?.title, "Updated")
        XCTAssertFalse(model.rows.contains { $0.title == "Finance" })
    }

    func testTopicPreviewTargetsStayWithinTheRequestedSubject() async throws {
        let path = "/api/v1/topics/travel/relation-previews"
        let model = try NativeRouteSurfaceViewModel(entry: entry(for: .topicDetail), client: makeClient())
        func section(subject: String = "travel", data: [String: String]) -> [String: Any] {
            [
                "page_info": ["has_next_page": false], "results": [["id": "r"]],
                "entity_relations": ["r": [
                    "id": "r", "subject_id": subject, "object_id": "target", "object_data": data,
                    "created_by_id": NSNull(), "created_at": "2026-06-01T12:00:00Z"
                ]]
            ]
        }
        let payload = [
            "faq": section(data: ["title": "FAQ", "post_type": "discussion", "slug": "help"]),
            "related": section(subject: "other", data: ["name": "Unrelated"]),
            "category": section(data: ["name": "Mismatch", "id": "different"]),
            "landing_page": section(data: ["title": "Website", "url": "https://example.org/"]),
            "terms_of_service": section(data: ["title": "Terms", "url": "https://name@example.org/"])
        ]
        CannedFeedURLProtocol.handlers[path] = try (JSONSerialization.data(withJSONObject: payload), 200)
        let rows = try await model.topicPreviewRows(client: makeClient(), id: "travel")
        XCTAssertEqual(rows.map(\.title), ["FAQ", "Website", "Terms"])
        XCTAssertEqual(rows.first?.targetPath, "/discussion/help")
        XCTAssertEqual(rows.first { $0.title == "Website" }?.externalURL?.absoluteString, "https://example.org/")
        XCTAssertNil(rows.last?.externalURL)

        let malformed = [
            "faq": section(data: ["title": "FAQ", "post_type": "discussion", "slug": "other#ignored"]),
            "related": section(data: ["name": "Related", "slug": ""]),
            "category": section(data: ["name": "Server", "topic_type": "fediverse_instance"])
        ]
        CannedFeedURLProtocol.handlers[path] = try (JSONSerialization.data(withJSONObject: malformed), 200)
        let repaired = try await model.topicPreviewRows(client: makeClient(), id: "travel")
        XCTAssertEqual(repaired.first { $0.title == "FAQ" }?.targetPath, "/discussion/target")
        XCTAssertEqual(repaired.first { $0.title == "Related" }?.targetPath, "/topic/target")
        XCTAssertEqual(repaired.first { $0.title == "Server" }?.targetPath, "/instance/target")

        let source = ["related": section(data: ["name": "Feed", "topic_type": "rss_feed", "slug": "news-feed"])]
        CannedFeedURLProtocol.handlers[path] = try (JSONSerialization.data(withJSONObject: source), 200)
        let related = try await model.topicPreviewRows(client: makeClient(), id: "travel")
        XCTAssertEqual(related.first?.targetPath, "/source/news-feed")
    }
}
