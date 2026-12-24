import Foundation
import ViewInspector
@testable import VouchaFeatures
import XCTest

@MainActor
final class NativeTopicExperiencesSurfaceTests: NativeRouteSurfaceViewModelTestCase {
    func testAnonymousExperienceShowsItsFactsAndLinkButNoAuthor() async throws {
        TopicExperiencesStub.topic("alpha")
        TopicExperiencesStub.summary("alpha", approved: 4)
        CannedFeedURLProtocol.handlers[TopicExperiencesStub.posts] = (
            Data("""
            {"results":[{"id":"anon"},{"id":"named"}],
             "posts":{
              "anon":{"id":"anon","slug":"anon-slug","post_type":"experience","title":"Quiet report",
                      "is_anonymous":true},
              "named":{"id":"named","post_type":"experience","title":"","created_by_id":"user-7",
                       "created_by":{"id":"user-7","username":"alice"}}},
             "users":{"user-7":{"id":"user-7","username":"alice"}},
             "post_experience_facts":{"anon":{"outcome":"approved","outcome_text":null,
              "occurred_on":"2026-03-01","occurred_precision":"month"}},
             "page_info":{"has_next_page":false,"end_cursor":null}}
            """.utf8), 200
        )
        var opened: String?
        let surface = try await surface { opened = $0 }
        let texts = try surface.inspect().findAll(ViewType.Text.self).map { try $0.string() }

        for expected in [
            "Recent public outcomes", "4", "Experience timeline", "Quiet report", "Untitled experience",
            "March 2026", "Date not reported", "Free-form"
        ] {
            XCTAssertTrue(texts.contains(expected), expected)
        }
        XCTAssertFalse(texts.contains { $0.contains("alice") || $0.contains("user-7") })
        try surface.inspect().find(button: "Quiet report").tap()
        XCTAssertEqual(opened, "/experience/anon-slug")
    }

    func testNoReportsShowTheEmptyStateAndNoSummaryOrTimeline() async throws {
        TopicExperiencesStub.topic("alpha")
        TopicExperiencesStub.summary("alpha", approved: 0)
        CannedFeedURLProtocol.handlers[TopicExperiencesStub.posts] = (TopicExperiencesStub.page([]), 200)

        let view = try await surface().inspect()

        XCTAssertNoThrow(try view.find(text: "No experiences found"))
        XCTAssertThrowsError(try view.find(text: "Recent public outcomes"))
        XCTAssertThrowsError(try view.find(text: "Experience timeline"))
    }

    private func surface(
        onNavigate: @escaping (String) -> Void = { _ in }
    ) async throws -> NativeTopicExperiencesSurface {
        let model = try NativeTopicExperiencesViewModel(client: makeClient())
        await model.show(topic: "alpha")
        return NativeTopicExperiencesSurface(viewModel: model, topic: "alpha", onNavigateToTargetPath: onNavigate)
    }
}
