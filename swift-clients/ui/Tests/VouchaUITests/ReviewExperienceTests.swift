import Foundation
import SwiftUI
import ViewInspector
@testable import VouchaAPI
@testable import VouchaFeatures
import VouchaLocalization
import VouchaModels
import VouchaTestSupport
import XCTest

/// The picker reads the producer's Experience list. The producer publishes no fixture of a review's
/// linked experiences, so those responses follow its `ReviewLinkedExperiences` contract.
@MainActor
final class ReviewExperienceTests: NativeRouteSurfaceViewModelTestCase {
    private let posts = "/api/v1/posts"
    private let limits = "/api/v1/content-limits"

    override func setUp() {
        super.setUp()
        CannedFeedURLProtocol.handlers[limits] = (ApiFixtureLoader.data("native.content-limits.default"), 200)
    }

    func testChoosingListsTheMembersOwnExperiences() async throws {
        CannedFeedURLProtocol.handlers[posts] = (ApiFixtureLoader.data("native.topics.experiences.list"), 200)
        let model = try picker()
        let view = NativeReviewExperiencePicker(model: model)
        XCTAssertNoThrow(try view.inspect().find(text: text(.extractedPostsReviewLinkedExperiencesMatchAnonymity)))

        XCTAssertNoThrow(try view.inspect().find(button: text(.extractedPostsReviewLinkedExperiencesChoose)))
        await model.loadMore()

        let query = try XCTUnwrap(CannedFeedURLProtocol.capturedURLs.last?.query)
        XCTAssertEqual(query, "creator=user-1&post_types=experience&sort=new&time_range=all")
        XCTAssertNoThrow(try view.inspect().find(text: "Approved in branch"))
        XCTAssertNoThrow(try view.inspect().find(text: "Still waiting for an answer"))
        XCTAssertThrowsError(try view.inspect().find(button: text(.nativeSwiftCommonLoadMore)))
    }

    func testLoadingMoreKeepsChoicesAndSkipsAnonymousExperiences() async throws {
        CannedFeedURLProtocol.handlers[posts] = (page([("e1", false), ("e2", true)], next: "c1"), 200)
        let model = try picker()
        await model.loadMore()
        try model.setSelected(XCTUnwrap(model.choices.first), true)
        CannedFeedURLProtocol.handlers[posts] = (page([("e3", false)]), 200)

        await model.loadMore()
        await model.loadMore()

        XCTAssertEqual(model.choices.map(\.id), ["e1", "e3"])
        XCTAssertEqual(model.submittedIds, ["e1"])
        XCTAssertTrue(CannedFeedURLProtocol.capturedURLs.last?.query?.hasSuffix("&after=c1") == true)
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(posts), 2)
    }

    func testAFailedLoadSaysSoAndCanBeRetried() async throws {
        CannedFeedURLProtocol.handlers[posts] = (Data("{}".utf8), 500)
        let model = try picker()
        await model.loadMore()
        let view = NativeReviewExperiencePicker(model: model)
        XCTAssertNoThrow(try view.inspect().find(text: text(.extractedPostsReviewLinkedExperiencesLoadFailed)))

        CannedFeedURLProtocol.handlers[posts] = (page([]), 200)
        await model.loadMore()

        XCTAssertNoThrow(try view.inspect().find(text: text(.extractedPostsReviewLinkedExperiencesEmpty)))
        XCTAssertThrowsError(try view.inspect().find(text: text(.extractedPostsReviewLinkedExperiencesLoadFailed)))
    }

    func testTheConfiguredLimitDisablesFurtherChoices() async throws {
        CannedFeedURLProtocol.handlers[posts] = (page([("e1", false), ("e2", false)]), 200)
        let model = try picker()
        await model.loadMore()
        XCTAssertEqual(model.linkLimit, 20)
        model.linkLimit = 1

        try model.setSelected(XCTUnwrap(model.choices.first), true)
        model.setSelected(model.choices[1], true)

        XCTAssertEqual(model.submittedIds, ["e1"])
        XCTAssertTrue(model.canChange("e1"))
        XCTAssertFalse(model.canChange("e2"))
    }

    func testNoChoiceIsListedUntilTheLimitIsRead() async throws {
        CannedFeedURLProtocol.handlers[limits] = (Data("{}".utf8), 500)
        CannedFeedURLProtocol.handlers[posts] = (page([("e1", false)]), 200)
        let model = try picker()

        await model.loadMore()

        XCTAssertTrue(model.loadFailed)
        XCTAssertTrue(model.choices.isEmpty)

        CannedFeedURLProtocol.handlers[limits] = (ApiFixtureLoader.data("native.content-limits.default"), 200)
        await model.loadMore()

        XCTAssertEqual(model.linkLimit, 20)
        XCTAssertEqual(model.choices.map(\.id), ["e1"])
    }

    func testPublishingAReviewSendsTheChosenExperiences() async throws {
        CannedFeedURLProtocol.handlers[posts] = (page([("e1", false)]), 200)
        for community in [nil, "cards"] {
            let viewModel = try composer(community: community)
            await viewModel.reviewExperiences.loadMore()
            XCTAssertNil(try body(viewModel)["review_experience_ids"])

            try viewModel.reviewExperiences.setSelected(XCTUnwrap(viewModel.reviewExperiences.choices.first), true)

            XCTAssertEqual(try body(viewModel)["review_experience_ids"] as? [String], ["e1"])
            viewModel.resetFormAfterPublish()
            XCTAssertNil(viewModel.reviewExperiences.submittedIds)
            XCTAssertTrue(viewModel.reviewExperiences.choices.isEmpty)
        }
    }

    func testSaveDraftKeepsEachReviewsExperienceLinksAfterTheFormResets() async throws {
        CannedFeedURLProtocol.handlers[posts] = (ApiFixtureLoader.data("native.topics.experiences.list"), 200)
        let model = try composer()
        await model.reviewExperiences.loadMore()
        let first = try XCTUnwrap(model.reviewExperiences.choices.first)
        let last = try XCTUnwrap(model.reviewExperiences.choices.last)
        XCTAssertNotEqual(first.id, last.id)
        for choice in [first, last] {
            model.title = "Same review title"
            model.reviewExperiences.setSelected(choice, true)
            model.saveDraft()
            XCTAssertNil(model.reviewExperiences.submittedIds)
        }
        model.postType = .discussion
        model.title = "Discussion"
        model.reviewExperiences.setSelected(first, true)
        model.saveDraft()

        let surface = NativePostComposeSurface(client: nil).drafts(viewModel: model)
        XCTAssertEqual(model.savedDrafts.map(\.linkedExperiences), [[], [last], [first]])
        XCTAssertNoThrow(try surface.inspect().find(text: last.title))
        XCTAssertNoThrow(try surface.inspect().find(text: first.title))
    }

    func testLinksAloneAreReviewDraftContent() throws {
        let model = try composer()
        model.title = ""
        model.reviewExperiences.setSelected(.init(id: "e1", title: "Applied", linguaRsDetectedLanguage: nil), true)
        XCTAssertTrue(model.canSaveDraft)
        model.postType = .discussion
        XCTAssertFalse(model.canSaveDraft)
    }

    func testASignedOutComposerOffersNoPicker() throws {
        let view = try NativeReviewExperiencePicker(
            model: ReviewExperiencePickerModel(client: makeClient(), userId: nil)
        )
        XCTAssertThrowsError(try view.inspect().find(ViewType.Button.self))
    }

    func testAReviewShowsItsLinkedExperiencesOnce() throws {
        let envelope = try JSONDecoder.vouchaFixtureDecoder.decode(
            PostEnvelope.self,
            from: experienceEnvelope(offered: false).appendingJSONField("""
            "review_linked_experiences":[
            {"id":"e1","title":"Applied","lingua_rs_detected_language":null,"series_preview":[
            {"id":"e3","title":"Followed up","slug":null,"declared_language":null,"lingua_rs_detected_language":null},
            {"id":"e2","title":"","slug":null,"declared_language":null,"lingua_rs_detected_language":null}]},
            {"id":"e2","title":"","lingua_rs_detected_language":null}]
            """)
        )
        var path: String?
        let view = try ReviewLinkedExperiencesView(
            experiences: XCTUnwrap(envelope.reviewLinkedExperiences), onNavigate: { path = $0 }
        )

        XCTAssertNoThrow(try view.inspect().find(text: text(.extractedPostsReviewLinkedExperiencesTitle)))
        XCTAssertNoThrow(try view.inspect().find(text: text(.sharedExperienceSeriesLatest)))
        try view.inspect().find(button: "Followed up").tap()
        XCTAssertEqual(path, "/experience/e3")
        try view.inspect().find(button: text(.extractedPostsReviewLinkedExperiencesUntitled)).tap()
        XCTAssertEqual(path, "/experience/e2")
        let untitled = text(.extractedPostsReviewLinkedExperiencesUntitled)
        XCTAssertEqual(
            try view.inspect().findAll(ViewType.Button.self) { try $0.labelView().text().string() == untitled }.count,
            1
        )
    }

    func testTheThreadKeepsTheLinkedExperiencesOfThePostItLoaded() async throws {
        CannedFeedURLProtocol.handlers["/api/v1/posts/post-1"] = (
            experienceEnvelope(offered: false).appendingJSONField(
                #""review_linked_experiences":[{"id":"e1","title":"Applied","lingua_rs_detected_language":null}]"#
            ), 200
        )
        let viewModel = try NativeCommentThreadViewModel(client: makeClient(), rootPostId: "post-1")

        try await viewModel.apply(detailResponse: makeClient().send(.post(idOrSlug: "post-1")))
        XCTAssertEqual(viewModel.reviewLinkedExperiences.map(\.id), ["e1"])

        viewModel.resetThreadMetadata()
        XCTAssertTrue(viewModel.reviewLinkedExperiences.isEmpty)
    }

    private func picker() throws -> ReviewExperiencePickerModel {
        try ReviewExperiencePickerModel(client: makeClient(), userId: "user-1")
    }

    private func composer(community: String? = nil) throws -> NativePostComposeViewModel {
        let viewModel = try NativePostComposeViewModel(
            client: makeClient(), communityIdOrSlug: community, initialPostType: .review, currentUserId: "user-1"
        )
        viewModel.title = "Title"
        return viewModel
    }

    private func body(_ viewModel: NativePostComposeViewModel) throws -> [String: Any] {
        let endpoint = viewModel.makeCreateEndpoint(turnstileToken: nil, idempotencyKey: "key")
        let encoder = JSONEncoder()
        encoder.keyEncodingStrategy = .convertToSnakeCase
        let payload = try XCTUnwrap(endpoint.body)
        let data = try encoder.encode(payload)
        return try XCTUnwrap(JSONSerialization.jsonObject(with: data) as? [String: Any])
    }

    private func page(_ experiences: [(String, Bool)], next: String? = nil) -> Data {
        let results = experiences.map { #"{"id":"\#($0.0)"}"# }.joined(separator: ",")
        let posts = experiences.map {
            #""\#($0.0)":{"id":"\#($0.0)","post_type":"experience","title":"Title \#($0.0)","# +
                #""created_at":"2026-01-01T00:00:00Z","privacy":"public","is_anonymous":\#($0.1),"# +
                #""root_post_id":null,"community_id":null,"deleted_at":null,"deleted_by_id":null,"locked_at":null,"# +
                #""locked_by_id":null,"archived_at":null,"archived_by_id":null,"clearance_reason":null,"# +
                #""clearance_updated_at":null,"updated_by_id":null}"#
        }.joined(separator: ",")
        let cursor = next.map { #""\#($0)""# } ?? "null"
        return Data("""
        {"results":[\(results)],"posts":{\(posts)},
         "page_info":{"has_next_page":\(next != nil),"end_cursor":\(cursor)}}
        """.utf8)
    }

    private func text(_ key: UiMessageKey) -> String {
        UiMessages.string(key, locale: .current)
    }
}

private extension Data {
    func appendingJSONField(_ field: String) -> Data {
        let json = String(decoding: self, as: UTF8.self).trimmingCharacters(in: .whitespacesAndNewlines)
        return Data("\(json.dropLast()),\(field)}".utf8)
    }
}
