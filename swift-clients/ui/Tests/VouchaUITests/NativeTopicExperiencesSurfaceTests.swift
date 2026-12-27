import Foundation
import ViewInspector
@testable import VouchaFeatures
import XCTest

@MainActor
final class NativeTopicExperiencesSurfaceTests: NativeRouteSurfaceViewModelTestCase {
    func testProducerReportsShowTheirFactsAndLinkButNoAuthor() async throws {
        TopicExperiencesStub.producer()
        var opened: String?
        let surface = try await surface(topic: TopicExperiencesStub.producerTopic) { opened = $0 }
        let texts = try surface.inspect().findAll(ViewType.Text.self).map { try $0.string() }

        for expected in [
            "Recent public outcomes", "Free-form", "Experience timeline", "Approved in branch", "Approved",
            "June 15, 2026", "May 2026", "Received the credit", "Pending", "Date not reported"
        ] {
            XCTAssertTrue(texts.contains(expected), expected)
        }
        XCTAssertFalse(texts.contains { $0.contains("testuser") })
        try surface.inspect().find(button: "Approved in branch").tap()
        XCTAssertEqual(opened, "/experience/experience-1111")
    }

    func testAnAnonymousReportWithoutATitleIsNamedUntitledAndNamesNoAuthor() async throws {
        TopicExperiencesStub.topic("alpha")
        TopicExperiencesStub.summary("alpha", approved: 0)
        CannedFeedURLProtocol.handlers[TopicExperiencesStub.posts] = (
            Data("""
            {"results":[{"id":"anon"},{"id":"named"}],
             "posts":{
              "anon":{"id":"anon","post_type":"experience","title":"Quiet report","is_anonymous":true},
              "named":{"id":"named","post_type":"experience","title":"","created_by_id":"user-7",
                       "created_by":{"id":"user-7","username":"alice"}}},
             "users":{"user-7":{"id":"user-7","username":"alice"}},
             "page_info":{"has_next_page":false,"end_cursor":null}}
            """.utf8), 200
        )

        let texts = try await surface().inspect().findAll(ViewType.Text.self).map { try $0.string() }

        XCTAssertTrue(texts.contains("Quiet report"))
        XCTAssertTrue(texts.contains("Untitled experience"))
        XCTAssertFalse(texts.contains { $0.contains("alice") || $0.contains("user-7") })
    }

    func testNoReportsShowTheEmptyStateAndNoSummaryOrTimeline() async throws {
        TopicExperiencesStub.topic("alpha")
        TopicExperiencesStub.summary("alpha", approved: 0)
        CannedFeedURLProtocol.handlers[TopicExperiencesStub.posts] = (TopicExperiencesStub.page([]), 200)

        let view = try await surface().inspect()

        XCTAssertNoThrow(try view.find(ViewType.TextField.self))
        XCTAssertNoThrow(try view.find(text: "Hot"))
        XCTAssertNoThrow(try view.find(text: "New"))
        XCTAssertNoThrow(try view.find(text: "No experiences found"))
        XCTAssertNoThrow(try view.find(text: "Try adjusting your search or filters"))
        XCTAssertThrowsError(try view.find(text: "Recent public outcomes"))
        XCTAssertThrowsError(try view.find(text: "Experience timeline"))
    }

    private func surface(
        topic: String = "alpha",
        onNavigate: @escaping (String) -> Void = { _ in }
    ) async throws -> NativeTopicExperiencesSurface {
        let model = try NativeTopicExperiencesViewModel(client: makeClient())
        await model.show(topic: topic)
        return NativeTopicExperiencesSurface(viewModel: model, topic: topic, onNavigateToTargetPath: onNavigate)
    }
}
