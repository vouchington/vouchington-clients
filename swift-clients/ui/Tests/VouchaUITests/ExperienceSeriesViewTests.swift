import Foundation
import SwiftUI
import ViewInspector
import VouchaAPI
@testable import VouchaFeatures
import VouchaLocalization
import VouchaModels
import VouchaTestSupport
import XCTest

/// The producer publishes no series fixture, so the responses here are written out.
@MainActor
final class ExperienceSeriesViewTests: NativeRouteSurfaceViewModelTestCase {
    func testPanelOffersOnlyWhatTheServerAllowsAndNavigates() throws {
        var path: String?
        let post = try seriesPost(offered: true, extra: """
        "can_follow_experience_series":true,"experience_series_neighbors":{
        "previous":[{"id":"post-0","title":"Earlier","slug":"earlier"}],
        "next":[{"id":"post-2","title":"","slug":null}]},
        """)
        let panel = try ExperienceSeriesPanel(
            post: post, client: makeClient(), currentUserId: "user-1", onNavigate: { path = $0 }
        )

        try panel.inspect().find(button: text(.sharedExperienceSeriesAddFollowUp)).tap()
        XCTAssertEqual(path, "/experiences/create?follow_up_to=post-1")
        try panel.inspect().find(button: "Earlier").tap()
        XCTAssertEqual(path, "/experience/post-0")
        XCTAssertEqual(destination(path), .postDetail)
        try panel.inspect().find(button: text(.sharedExperienceSeriesUntitled)).tap()
        XCTAssertEqual(path, "/experience/post-2")
        XCTAssertEqual(destination(path), .postDetail)
        XCTAssertNoThrow(try panel.inspect().find(text: text(.sharedExperienceSeriesPrevious)))
        XCTAssertNoThrow(try panel.inspect().find(text: text(.sharedExperienceSeriesNext)))
        XCTAssertNoThrow(try panel.inspect().find(ViewType.View<ExperienceSeriesFollowButton>.self))

        let signedOut = try ExperienceSeriesPanel(
            post: seriesPost(offered: false), client: makeClient(), currentUserId: nil, onNavigate: { _ in }
        )
        XCTAssertThrowsError(try signedOut.inspect().find(ViewType.Button.self))
    }

    func testLatestLinksDoNotLinkTheCardsOwnPost() throws {
        let preview = """
        "experience_series_preview":[{"id":"post-1","title":"This one"},{"id":"post-2","title":"Newer"}],
        """
        var path: String?
        let links = try ExperienceSeriesLatestLinks(
            post: seriesPost(offered: false, extra: preview), viewerId: nil, isStaffViewer: false,
            onNavigate: { path = $0 }
        )

        XCTAssertThrowsError(try links.inspect().find(button: "This one"))
        try links.inspect().find(button: "Newer").tap()

        XCTAssertEqual(path, "/experience/post-2")
        XCTAssertEqual(destination(path), .postDetail)
        XCTAssertNoThrow(try links.inspect().find(text: text(.sharedExperienceSeriesLatest)))
    }

    func testFollowButtonShowsTheNewStateAndAFailure() async throws {
        CannedFeedURLProtocol.handlers["/api/v1/bookmarks/experience_series/post-1"] = (
            Data(#"{"bookmarks":{}}"#.utf8), 200
        )
        CannedFeedURLProtocol.handlers["/api/v1/bookmarks/experience_series/post-1/follow"] = (
            Data(#"{"bookmark":{}}"#.utf8), 200
        )
        let button = try ExperienceSeriesFollowButton(client: makeClient(), postId: "post-1")
        try await button.inspect().vStack().callTask()

        try button.inspect().find(button: text(.nativeSwiftDesignSystemFollow)).tap()
        // The label changes before the request settles, and a tap while it is pending does nothing.
        await waitUntil {
            (try? button.inspect().find(button: text(.nativeSwiftDesignSystemFollowing)).isDisabled()) == false
        }
        XCTAssertNoThrow(try button.inspect().find(button: text(.nativeSwiftDesignSystemFollowing)))

        CannedFeedURLProtocol.handlers["/api/v1/bookmarks/experience_series/post-1/follow"] = (
            Data(#"{"message":"offline"}"#.utf8), 503
        )
        try button.inspect().find(button: text(.nativeSwiftDesignSystemFollowing)).tap()
        await waitUntil { (try? button.inspect().vStack().text(1)) != nil }
        XCTAssertNoThrow(try button.inspect().vStack().text(1))
    }

    func testFirstPageFailureIdentifiesSeriesAndClearsAfterRetry() async throws {
        let path = "/api/v1/my/experience-series"
        CannedFeedURLProtocol.handlers[path] = (Data(#"{"message":"offline"}"#.utf8), 503)
        let section = try ExperienceSeriesRelationshipsSection(client: makeClient())
        try await section.inspect().vStack().callTask()
        XCTAssertNoThrow(try section.inspect().find(text: text(.sharedExperienceSeriesManagement)))
        XCTAssertNoThrow(try section.inspect().find(text: text(.nativeCommonSomethingWentWrong)))
        XCTAssertNoThrow(try section.inspect().find(text: text(.nativeCommonRetry)))

        CannedFeedURLProtocol.handlers[path] = (
            Data(#"{"results":[],"page_info":{"has_next_page":false,"end_cursor":null}}"#.utf8), 200
        )
        try section.inspect().find(ViewType.Button.self).tap()
        await waitUntil { CannedFeedURLProtocol.capturedPathCount(path) == 2 &&
            (try? section.inspect().find(ViewType.Button.self)) == nil
        }
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(path), 2)
        XCTAssertThrowsError(try section.inspect().find(text: text(.sharedExperienceSeriesManagement)))
        XCTAssertThrowsError(try section.inspect().find(text: text(.nativeCommonSomethingWentWrong)))
        XCTAssertThrowsError(try section.inspect().find(ViewType.Button.self))
    }

    func testRelationshipsListOffersUnfollowAndUnsubscribeSeparately() async throws {
        CannedFeedURLProtocol.handlers["/api/v1/my/experience-series"] = (
            Data("""
            {"results":[{"id":"r1","title":null,"declared_language":null,"lingua_rs_detected_language":null,
            "followed_at":"2026-01-02T03:04:05Z","subscribed_at":"2026-01-02T03:04:05Z"}],
            "page_info":{"has_next_page":false,"end_cursor":null}}
            """.utf8), 200
        )
        CannedFeedURLProtocol.handlers["/api/v1/my/experience-series/r1/follow"] = (Data(), 204)
        CannedFeedURLProtocol.handlers["/api/v1/my/experience-series/r1/subscribe"] = (
            Data(#"{"message":"offline"}"#.utf8), 503
        )
        let section = try ExperienceSeriesRelationshipsSection(client: makeClient())
        try await section.inspect().vStack().callTask()
        XCTAssertNoThrow(try section.inspect().find(text: text(.sharedExperienceSeriesManagement)))
        XCTAssertNoThrow(try section.inspect().find(text: text(.sharedExperienceSeriesUnavailable)))

        try section.inspect().find(button: text(.sharedExperienceSeriesUnfollow)).tap()
        await waitUntil {
            (try? section.inspect().find(button: text(.sharedExperienceSeriesUnfollow))) == nil
        }
        XCTAssertThrowsError(try section.inspect().find(button: text(.sharedExperienceSeriesUnfollow)))

        try section.inspect().find(button: text(.sharedExperienceSeriesUnsubscribe)).tap()
        await waitUntil {
            (try? section.inspect().find(text: text(.nativeCommonSomethingWentWrong))) != nil
        }
        XCTAssertNoThrow(try section.inspect().find(text: text(.nativeCommonSomethingWentWrong)))
        XCTAssertNoThrow(try section.inspect().find(button: text(.sharedExperienceSeriesUnsubscribe)))
    }

    func testFollowUpSurfaceShowsTheComposerOnlyOnceTheExperienceLoads() async throws {
        CannedFeedURLProtocol.handlers["/api/v1/posts/post-1"] = (experienceEnvelope(offered: true), 200)
        let surface = try ExperienceFollowUpSurface(client: makeClient(), anchorId: "post-1") { followUp in
            Text(verbatim: "composer for \(followUp.postId)")
        }
        XCTAssertThrowsError(try surface.inspect().find(text: "composer for post-1"))

        try await surface.inspect().find(ViewType.ProgressView.self).callTask()

        XCTAssertNoThrow(try surface.inspect().find(text: "composer for post-1"))

        CannedFeedURLProtocol.handlers["/api/v1/posts/post-1"] = (experienceEnvelope(offered: false), 200)
        let refused = try ExperienceFollowUpSurface(client: makeClient(), anchorId: "post-1") { _ in
            Text(verbatim: "composer")
        }
        try await refused.inspect().find(ViewType.ProgressView.self).callTask()
        XCTAssertNoThrow(try refused.inspect().find(button: text(.nativeCommonRetry)))
        XCTAssertThrowsError(try refused.inspect().find(text: "composer"))

        // Retry leaves the request to the spinner it shows, so a second load cannot replace a composer.
        let requests = CannedFeedURLProtocol.capturedPathCount("/api/v1/posts/post-1")
        try refused.inspect().find(button: text(.nativeCommonRetry)).tap()
        await waitUntil { (try? refused.inspect().find(ViewType.ProgressView.self)) != nil }
        try await refused.inspect().find(ViewType.ProgressView.self).callTask()
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount("/api/v1/posts/post-1"), requests + 1)
    }

    func testAnonymousFollowUpComposerSaysSo() throws {
        let envelope = try JSONDecoder.vouchaFixtureDecoder.decode(
            PostEnvelope.self,
            from: Data(String(decoding: experienceEnvelope(offered: true), as: UTF8.self)
                .replacingOccurrences(of: #""is_anonymous":false"#, with: #""is_anonymous":true"#).utf8)
        )
        let surface = try NativePostComposeSurface(
            client: makeClient(), followUp: XCTUnwrap(ExperienceFollowUp(envelope: envelope))
        )

        XCTAssertNoThrow(try surface.inspect().find(text: text(.sharedExperienceSeriesAddFollowUp)))
        XCTAssertNoThrow(try surface.inspect().find(text: text(.nativeSwiftModerationReportsReviewQueueAnonymous)))
    }

    func testFollowUpRouteLoadsTheExperienceFirstAndAsksASignedOutMemberToSignIn() throws {
        let route = try XCTUnwrap(NativeRouteCatalog.matchingRoute(for: "/experiences/create?follow_up_to=post-1"))
        let surface = try NativeRouteDestinationSurface(
            entry: route.entry, client: makeClient(), routeMatch: route.match, routeQuery: nil,
            isSignedIn: false, showSignIn: {}
        )

        XCTAssertNoThrow(try surface.inspect().find(text: text(.nativeAuthSignInToContinue)))

        let signedIn = try NativeRouteDestinationSurface(
            entry: route.entry, client: makeClient(), routeMatch: route.match, routeQuery: nil,
            isSignedIn: true, showSignIn: {}
        )
        XCTAssertNoThrow(try signedIn.inspect().find(ViewType.ProgressView.self))
        XCTAssertThrowsError(try signedIn.inspect().find(button: text(.nativeSwiftPostComposePublish)))
    }

    private func seriesPost(offered: Bool, extra: String = "") throws -> Post {
        try JSONDecoder.vouchaFixtureDecoder.decode(
            PostEnvelope.self, from: experienceEnvelope(offered: offered, extra: extra)
        ).post
    }

    private func destination(_ path: String?) -> NativeRouteDestinationIdentifier? {
        path.flatMap { NativeRouteCatalog.matchingRoute(for: $0)?.entry.destinationIdentifier }
    }

    private func text(_ key: UiMessageKey) -> String {
        UiMessages.string(key, locale: .current)
    }

    private func waitUntil(_ condition: () -> Bool) async {
        for _ in 0 ..< 500 where !condition() {
            try? await Task.sleep(for: .milliseconds(10))
        }
    }
}
