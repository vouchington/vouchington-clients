import Foundation
import ViewInspector
@testable import VouchaFeatures
import VouchaLocalization
import XCTest

extension CommunityViewModelTests {
    func testModlogRowsNameEachPostStateAndLinkOnlyTheOnesThatOpen() async throws {
        let viewModel = try await loadModlog([Self.modlogPage(entries: [
            .init("open", post: ["title": "Open post", "slug": "open-post", "declared_language": "fr"]),
            .init("closed", post: ["title": "Closed post", "can_open": false]),
            .init("gone", post: ["title_state": "deleted", "title": NSNull()]),
            .init("hidden", post: ["title_state": "unavailable", "title": NSNull()]),
            .init("untitled", post: ["title": NSNull()]),
            .init("newer", post: ["title_state": "archived", "title": "Hidden"]),
            .init("comment", post: [
                "post_type": "comment", "title": NSNull(), "root_post_id": "root-1",
                "root_post_type": "discussion", "root_slug": "root-post"
            ]),
            .init("gone-comment", post: [
                "post_type": "comment", "title_state": "deleted", "title": NSNull()
            ]),
            .init("hidden-comment", post: [
                "post_type": "comment", "title_state": "unavailable", "title": NSNull()
            ])
        ])])

        let details = { viewModel.modlogDetails(rowId: $0) }
        XCTAssertEqual(details("open")?.title, .userContent("Open post"))
        XCTAssertEqual(details("open")?.targetPath, "/discussion/open-post")
        XCTAssertEqual(details("open")?.declaredLanguage, "fr")
        XCTAssertEqual(details("closed")?.title, .userContent("Closed post"))
        XCTAssertNil(details("closed")?.targetPath)
        XCTAssertEqual(details("gone")?.title, .message(.moderationModlogPostDeleted))
        XCTAssertEqual(details("hidden")?.title, .message(.moderationModlogPostUnavailable))
        XCTAssertNil(details("hidden")?.targetPath)
        XCTAssertEqual(
            details("untitled")?.title,
            .message(.extractedCommunitiesCommunityAutomodReviewActionUntitledPost45419482)
        )
        XCTAssertEqual(details("newer")?.title, .message(.moderationModlogPostUnavailable))
        XCTAssertNil(details("newer")?.targetPath)
        XCTAssertEqual(details("comment")?.title, .message(.moderationModlogComment))
        XCTAssertEqual(details("comment")?.targetPath, "/discussion/root-post/comment/post-comment")
        XCTAssertEqual(details("gone-comment")?.title, .message(.moderationModlogCommentDeleted))
        XCTAssertEqual(details("hidden-comment")?.title, .message(.moderationModlogCommentUnavailable))
    }

    func testModlogRowsShowTheRuleAndOfferReinstateOnlyForRemovals() async throws {
        let viewModel = try await loadModlog([Self.modlogPage(entries: [
            // The usual rule removal: the viewer cannot open the post, and can still reinstate it.
            .init(
                "ruled",
                post: ["can_open": false, "reinstate_source_key": "community_prompt:post-1"],
                rule: "No referral links"
            ),
            .init("rejected", action: "reject", post: ["reinstate_source_key": "source-2"], rule: NSNull()),
            .init("approved", action: "approve", post: ["reinstate_source_key": "source-3"]),
            .init("unrecoverable", post: [:])
        ])])

        XCTAssertEqual(
            viewModel.modlogDetails(rowId: "ruled")?.rule,
            .message(
                .extractedCommunitiesModQueuePostsAutomodRule2a7d4b18,
                parameters: ["rule": "No referral links"]
            )
        )
        // A server from before rules were recorded per entry can send a null wording.
        XCTAssertNil(viewModel.modlogDetails(rowId: "rejected")?.rule)
        XCTAssertNil(viewModel.modlogDetails(rowId: "approved")?.rule)
        XCTAssertNil(viewModel.modlogDetails(rowId: "ruled")?.targetPath)
        XCTAssertEqual(viewModel.modlogDetails(rowId: "ruled")?.reinstateSourceKey, "community_prompt:post-1")
        XCTAssertEqual(viewModel.modlogDetails(rowId: "rejected")?.reinstateSourceKey, "source-2")
        XCTAssertNil(viewModel.modlogDetails(rowId: "approved")?.reinstateSourceKey)
        XCTAssertNil(viewModel.modlogDetails(rowId: "unrecoverable")?.reinstateSourceKey)
    }

    func testReinstateSendsFeedbackThenReadsTheLoadedRowsAgain() async throws {
        let offered = Self.modlogPage(entries: [.init("row", post: ["reinstate_source_key": "source-1"])])
        let applied = Self.modlogPage(entries: [
            .init("new", action: "approve", post: [:]), .init("row", post: [:])
        ])
        let viewModel = try await loadModlog([offered, applied])
        CannedFeedURLProtocol.handlers[Self.feedbackPath] = (Data(#"{"applied_action":true}"#.utf8), 200)

        await viewModel.reinstateModlogPost(rowId: "row")

        let request = try XCTUnwrap(CannedFeedURLProtocol.capturedRequests.first { $0.method == "POST" })
        XCTAssertEqual(request.url.path, Self.feedbackPath)
        XCTAssertEqual(
            try JSONSerialization.jsonObject(with: XCTUnwrap(request.body?.data(using: .utf8))) as? [String: String],
            ["source_key": "source-1", "outcome": "false_positive", "action": "reinstate"]
        )
        XCTAssertEqual(viewModel.summary.rows.map(\.id), ["new", "row"])
        XCTAssertNil(viewModel.modlogDetails(rowId: "row")?.reinstateSourceKey)
        XCTAssertNil(viewModel.modlogReinstate.sendingRowId)
        XCTAssertEqual(viewModel.modlogReinstate.resultRowId, "row")
        XCTAssertEqual(
            viewModel.modlogReinstate.result,
            UiMessage(.extractedCommunitiesCommunityAutomodReviewPanelPostReinstated7ba8307f)
        )
    }

    func testAReinstateThatReturnsThePostToTheQueueSaysSoAndOffersTheQueue() async throws {
        let offered = Self.modlogPage(entries: [.init("row", post: ["reinstate_source_key": "source-1"])])
        let viewModel = try await loadModlog([offered, Self.modlogPage(entries: [.init("row", post: [:])])])
        CannedFeedURLProtocol.handlers[Self.feedbackPath] = (
            Data(#"{"applied_action":true,"returned_to_queue":true}"#.utf8), 200
        )

        await viewModel.reinstateModlogPost(rowId: "row")

        XCTAssertEqual(viewModel.modlogReinstate.result, UiMessage(.moderationModlogReturnedToQueue))
        let view = try CommunityModlogRowView(
            viewModel: viewModel,
            row: XCTUnwrap(viewModel.summary.rows.first),
            details: XCTUnwrap(viewModel.modlogDetails(rowId: "row")),
            onNavigate: { _ in },
            keepFocus: {}
        )
        XCTAssertNoThrow(try view.inspect().find(text: "Approve it to publish it."))
        try view.inspect().find(button: "Open queue").tap()
        XCTAssertEqual(viewModel.selectedTab, .moderation)
        XCTAssertEqual(viewModel.approvalQueue.revision, 1)
        XCTAssertEqual(viewModel.approvalQueue.scrollPosition, viewModel.approvalQueueID)
    }

    func testOpenQueueOnModerationTabTargetsEachReloadedQueue() throws {
        let model = CommunityDetailViewModel(
            client: nil, slug: "builders", initialTab: .moderation, isAdministrator: true
        )
        let surface = CommunityWorkspaceSurface(viewModel: model)
        XCTAssertNil(model.approvalQueue.scrollPosition)
        for _ in 0 ..< 2 {
            let previous = model.approvalQueueID
            model.statusMessage = UiMessage(.moderationModlogReturnedToQueue)
            try surface.inspect().find(button: "Open queue").tap()
            XCTAssertNil(model.statusMessage)
            let queue = try surface.inspect().find(CommunityApprovalQueueView.self)
            let target = try XCTUnwrap(queue.id() as? CommunityApprovalQueueID)
            XCTAssertNotEqual(previous, target)
            XCTAssertEqual(model.approvalQueue.scrollPosition, target)
        }
    }

    func testReinstateThatAppliedNothingIsNotReportedAsSuccess() async throws {
        let offered = Self.modlogPage(entries: [.init("row", post: ["reinstate_source_key": "source-1"])])
        let viewModel = try await loadModlog([offered, offered])
        CannedFeedURLProtocol.handlers[Self.feedbackPath] = (Data(#"{"applied_action":false}"#.utf8), 200)

        await viewModel.reinstateModlogPost(rowId: "row")

        XCTAssertEqual(
            viewModel.modlogReinstate.result,
            UiMessage(.extractedCommunitiesCommunityAutomodReviewPanelPostNotReinstatedC4a8f631)
        )
        XCTAssertEqual(viewModel.modlogDetails(rowId: "row")?.reinstateSourceKey, "source-1")
    }

    func testProducerHistoryShowsEveryPostStateAndACommentReinstateThatAppliedNothing() async throws {
        let page = ApiFixtureLoader.data("native.communities.modlog.posts")
        let viewModel = try await loadModlog([page, page])
        func id(_ suffix: Int) -> String {
            "70000000-0000-7000-8000-00000000\(suffix)"
        }
        func details(_ suffix: Int) -> CommunityModlogDetails? {
            viewModel.modlogDetails(rowId: id(suffix))
        }

        XCTAssertEqual(details(9_870)?.title, .userContent("Un titre en français"))
        XCTAssertEqual(details(9_870)?.targetPath, "/discussion/un-titre-en-francais")
        XCTAssertEqual(details(9_870)?.declaredLanguage, "fr")
        XCTAssertNil(details(9_871)?.targetPath)
        XCTAssertEqual(details(9_871)?.reinstateSourceKey?.hasPrefix("community_prompt:"), true)
        for (row, wording) in [(9_870, "No adverts."), (9_871, "No referral links."), (9_872, "No spoilers.")] {
            XCTAssertEqual(
                details(row)?.rule,
                .message(.extractedCommunitiesModQueuePostsAutomodRule2a7d4b18, parameters: ["rule": wording]),
                wording
            )
        }
        XCTAssertNil(details(9_872)?.reinstateSourceKey)
        XCTAssertEqual(details(9_873)?.title, .message(.moderationModlogPostDeleted))
        XCTAssertEqual(details(9_874)?.title, .message(.moderationModlogPostUnavailable))
        XCTAssertEqual(details(9_875)?.title, .message(.moderationModlogComment))
        XCTAssertEqual(
            details(9_875)?.targetPath,
            "/discussion/discussion-with-a-removed-comment/comment/\(id(9_855))"
        )
        XCTAssertNil(details(9_875)?.rule)

        CannedFeedURLProtocol.handlers[Self.feedbackPath] = (
            ApiFixtureLoader.data("native.communities.automod-feedback.create.not-applied"), 201
        )
        await viewModel.reinstateModlogPost(rowId: id(9_875))

        let sent = try XCTUnwrap(CannedFeedURLProtocol.capturedRequests.first { $0.method == "POST" })
        XCTAssertTrue(try XCTUnwrap(sent.body).contains("agent_moderation:\(id(9_845))"))
        XCTAssertEqual(
            viewModel.modlogReinstate.result,
            UiMessage(.extractedCommunitiesCommunityAutomodReviewPanelPostNotReinstatedC4a8f631)
        )
    }

    func testReinstateReadsEveryLoadedPageAgain() async throws {
        let first = Self.modlogPage(entries: [.init("one", post: [:])], next: "cursor-1")
        let second = Self.modlogPage(entries: [.init("two", post: ["reinstate_source_key": "source-1"])])
        let viewModel = try await loadModlog([first, second, first, second])
        await viewModel.loadMoreRows()
        CannedFeedURLProtocol.handlers[Self.feedbackPath] = (Data(#"{"applied_action":true}"#.utf8), 200)

        await viewModel.reinstateModlogPost(rowId: "two")

        XCTAssertEqual(viewModel.summary.rows.map(\.id), ["one", "two"])
        XCTAssertFalse(viewModel.rowPagination.hasMore)
        XCTAssertEqual(
            CannedFeedURLProtocol.capturedURLs.filter { $0.path == Self.modlogPath }.map(\.query),
            [nil, "after=cursor-1", nil, "after=cursor-1"]
        )
    }

    func testReinstateKeepsTheRowsWhenTheServerRepeatsACursor() async throws {
        let first = Self.modlogPage(entries: [.init("one", post: [:])], next: "cursor-1")
        let second = Self.modlogPage(entries: [.init("two", post: ["reinstate_source_key": "source-1"])])
        // Neither later page holds the last row again, and both end at the same cursor.
        let viewModel = try await loadModlog([first, second, first, first])
        await viewModel.loadMoreRows()
        CannedFeedURLProtocol.handlers[Self.feedbackPath] = (Data(#"{"applied_action":true}"#.utf8), 200)

        await viewModel.reinstateModlogPost(rowId: "two")

        XCTAssertEqual(viewModel.summary.rows.map(\.id), ["one", "two"])
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(Self.modlogPath), 4)
        XCTAssertNil(viewModel.modlogReinstate.sendingRowId)
    }

    func testReinstateSendsOnceAndDropsAnAnswerThatArrivesAfterAReload() async throws {
        let offered = Self.modlogPage(entries: [.init("row", post: ["reinstate_source_key": "source-1"])])
        let viewModel = try await loadModlog([offered, offered])
        CannedFeedURLProtocol.handlers[Self.feedbackPath] = (Data(#"{"applied_action":true}"#.utf8), 200)
        CannedFeedURLProtocol.suspendResponse(path: Self.feedbackPath)

        let send = Task { await viewModel.reinstateModlogPost(rowId: "row") }
        let suspended = await CannedFeedURLProtocol.waitForSuspendedResponse(path: Self.feedbackPath)
        XCTAssertTrue(suspended)
        await viewModel.reinstateModlogPost(rowId: "row")
        await viewModel.load()
        await viewModel.reinstateModlogPost(rowId: "row")
        CannedFeedURLProtocol.releaseResponse(path: Self.feedbackPath)
        await send.value

        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(Self.feedbackPath), 1)
        XCTAssertNil(viewModel.modlogReinstate.result)
        XCTAssertNil(viewModel.modlogReinstate.sendingRowId)
    }

    func testFailedReinstateKeepsTheRowAndOffersItAgain() async throws {
        let offered = Self.modlogPage(entries: [.init("row", post: ["reinstate_source_key": "source-1"])])
        let viewModel = try await loadModlog([offered, offered])
        CannedFeedURLProtocol.handlers[Self.feedbackPath] = (Data("{}".utf8), 500)

        await viewModel.reinstateModlogPost(rowId: "row")

        XCTAssertEqual(
            viewModel.modlogReinstate.result,
            UiMessage(.extractedCommunitiesCommunityAutomodReviewPanelFailedToSaveAutomodReviewC1bee2b5)
        )
        XCTAssertNil(viewModel.modlogReinstate.sendingRowId)
        XCTAssertEqual(viewModel.summary.rows.map(\.id), ["row"])
        XCTAssertEqual(viewModel.modlogDetails(rowId: "row")?.reinstateSourceKey, "source-1")
    }

    func testAnUnreadableReinstateReplyIsNoFailureOnceTheHistoryDropsTheOffer() async throws {
        let offered = Self.modlogPage(entries: [.init("row", post: ["reinstate_source_key": "source-1"])])
        let restored = Self.modlogPage(entries: [.init("row", post: [:])])
        let viewModel = try await loadModlog([offered, restored])
        CannedFeedURLProtocol.handlers[Self.feedbackPath] = (Data("not json".utf8), 200)

        await viewModel.reinstateModlogPost(rowId: "row")

        XCTAssertNil(viewModel.modlogReinstate.result)
        XCTAssertNil(viewModel.modlogReinstate.sendingRowId)
        XCTAssertNil(viewModel.modlogDetails(rowId: "row")?.reinstateSourceKey)
    }

    func testARefusedReinstateIsAFailureEvenWhenTheOfferIsGone() async throws {
        let offered = Self.modlogPage(entries: [.init("row", post: ["reinstate_source_key": "source-1"])])
        let viewModel = try await loadModlog([offered, Self.modlogPage(entries: [.init("row", post: [:])])])
        CannedFeedURLProtocol.handlers[Self.feedbackPath] = (Data("{}".utf8), 403)

        await viewModel.reinstateModlogPost(rowId: "row")

        XCTAssertEqual(
            viewModel.modlogReinstate.result,
            UiMessage(.extractedCommunitiesCommunityAutomodReviewPanelFailedToSaveAutomodReviewC1bee2b5)
        )
    }

    func testATimedOutReinstateThatWasAppliedIsNotAFailure() async throws {
        let offered = Self.modlogPage(entries: [.init("row", post: ["reinstate_source_key": "source-1"])])
        let viewModel = try await loadModlog([offered, Self.modlogPage(entries: [.init("row", post: [:])])])
        CannedFeedURLProtocol.handlers[Self.feedbackPath] = (Data("{}".utf8), 408)

        await viewModel.reinstateModlogPost(rowId: "row")

        XCTAssertNil(viewModel.modlogReinstate.result)
        XCTAssertNil(viewModel.modlogDetails(rowId: "row")?.reinstateSourceKey)
    }

    func testModlogRowRendersTheTitleLinkRuleAndReinstate() async throws {
        let viewModel = try await loadModlog([Self.modlogPage(entries: [
            .init(
                "row",
                post: ["title": "**Bold** title", "slug": "open-post", "reinstate_source_key": "source-1"],
                rule: "No links"
            )
        ])])
        var opened: [String] = []
        let view = try CommunityModlogRowView(
            viewModel: viewModel,
            row: XCTUnwrap(viewModel.summary.rows.first),
            details: XCTUnwrap(viewModel.modlogDetails(rowId: "row")),
            onNavigate: { opened.append($0) },
            keepFocus: {}
        )

        let title = try view.inspect().find(viewWithAccessibilityIdentifier: "community-modlog-post-row")
        XCTAssertEqual(try title.button().labelView().text().string(), "**Bold** title")
        try title.button().tap()
        XCTAssertEqual(opened, ["/discussion/open-post"])
        XCTAssertNoThrow(try view.inspect().find(text: "Rule: No links"))
        XCTAssertNoThrow(try view.inspect().find(button: "Reinstate"))
    }

    private static let modlogPath = "/api/v1/communities/builders/modlog"
    private static let feedbackPath = "/api/v1/communities/builders/automod/recent-actions/feedback"

    private func loadModlog(_ pages: [Data]) async throws -> CommunityDetailViewModel {
        registerDetailFixtures(membershipRole: "moderator")
        CannedFeedURLProtocol.handlers["/api/v1/communities/builders/moderator-vacation"] = (
            Data(#"{"vacation":null,"should_suppress_community_digests_while_on_vacation":false}"#.utf8), 200
        )
        CannedFeedURLProtocol.queuedHandlers[Self.modlogPath] = pages.map { ($0, 200, 0) }
        let viewModel = try CommunityDetailViewModel(
            client: makeClient(), slug: "builders", initialTab: .modlog, currentUserId: "user-1"
        )
        await viewModel.load()
        return viewModel
    }

    private struct ModlogEntry {
        let id: String
        let action: String
        let post: [String: Any]
        let rule: Any?

        init(_ id: String, action: String = "remove", post: [String: Any], rule: Any? = nil) {
            self.id = id
            self.action = action
            self.post = post
            self.rule = rule
        }
    }

    private static func modlogPage(entries: [ModlogEntry], next: String? = nil) -> Data {
        var actions: [String: Any] = [:]
        var posts: [String: Any] = [:]
        var rules: [String: Any] = [:]
        for entry in entries {
            let postId = "post-\(entry.id)"
            actions[entry.id] = [
                "id": entry.id, "action_type": entry.action, "post_id": postId,
                "metadata": [String: String](), "created_at": "2026-01-01T00:00:00Z"
            ] as [String: Any]
            // The server sends every post field, with null for the ones that do not apply.
            posts[postId] = [
                "id": postId, "post_type": "discussion", "title_state": "shown", "title": "A post",
                "can_open": true, "declared_language": NSNull(), "lingua_rs_detected_language": NSNull(),
                "slug": NSNull(), "root_post_id": NSNull(), "root_post_type": NSNull(),
                "root_slug": NSNull(), "reinstate_source_key": NSNull()
            ].merging(entry.post) { _, new in new }
            if let rule = entry.rule { rules[entry.id] = ["rule_text": rule] }
        }
        let body: [String: Any] = [
            "results": entries.map { ["id": $0.id] },
            "page_info": [
                "has_next_page": next != nil, "start_cursor": NSNull(), "end_cursor": next ?? NSNull()
            ] as [String: Any],
            "moderator_actions": actions, "users": [String: String](),
            "posts": posts, "automod_rules": rules
        ]
        // Every value above is a JSON type, so encoding cannot fail.
        return (try? JSONSerialization.data(withJSONObject: body)) ?? Data()
    }
}
