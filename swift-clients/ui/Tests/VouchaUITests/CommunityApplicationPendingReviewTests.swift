import Foundation
import SwiftUI
import ViewInspector
import VouchaDesignSystem
@testable import VouchaFeatures
import XCTest

@MainActor
final class CommunityApplicationPendingReviewTests: NativeRouteSurfaceViewModelTestCase {
    func testTappingReceivedNotificationLoadsTheApplicationsQueue() async throws {
        let client = try makeClient()
        let inbox = NotificationsListViewModel(client: client)
        let notifications = "/api/v1/my/notifications"
        CannedFeedURLProtocol.handlers[notifications] = (ApiFixtureLoader.data("swift.notifications.default"), 200)
        await inbox.load()
        let notice = try XCTUnwrap(inbox.items.first { $0.kind == .communityApplicationReceived })
        CannedFeedURLProtocol.handlers[notifications + "/" + notice.id] = (Data("{}".utf8), 204)
        let navigated = expectation(description: "Opened the application notification")
        var path: String?
        var view = NotificationsListView(viewModel: inbox) {
            path = $0
            navigated.fulfill()
        }
        CannedFeedURLProtocol.handlers[notifications + "/unread"] = (Data("{}".utf8), 200)
        var tap: (() throws -> Void)?
        let mounted = view.on(\.inspectionDidAppear) { inspection in
            tap = {
                // Inspect the selected row without evaluating every card outside its SwiftUI environment.
                let rows = try inspection.find(ViewType.ForEach.self)
                let index = try XCTUnwrap(inbox.items.firstIndex { $0.id == notice.id })
                let card = try rows.tupleView(index).view(NotificationCard.self, 0)
                XCTAssertEqual(try card.actualView().notification.id, notice.id)
                try card.callOnTapGesture()
            }
        }
        ViewHosting.host(view: view)
        defer { ViewHosting.expel() }
        await fulfillment(of: [mounted], timeout: 3)
        try XCTUnwrap(tap)()
        await fulfillment(of: [navigated], timeout: 3)
        XCTAssertTrue(inbox.isRead(notice))
        let route = try XCTUnwrap(NativeRouteCatalog.matchingRoute(for: XCTUnwrap(path)))
        guard case let .detail(slug, tab, form, _) = CommunitySurfaceMode.mode(for: route.match) else {
            return XCTFail("Expected community detail")
        }
        XCTAssertEqual(slug, "test-community")
        XCTAssertEqual(tab, .applications)
        XCTAssertFalse(form)
        let base = "/api/v1/communities/test-community"
        CannedFeedURLProtocol.handlers[base] = (ApiFixtureLoader.data("web.communities.show.default"), 200)
        CannedFeedURLProtocol.handlers[base + "/list-items/counts"] = (
            ApiFixtureLoader.data("web.communities.list-items.counts.default"), 200
        )
        CannedFeedURLProtocol.handlers[base + "/application-questions"] = (
            ApiFixtureLoader.data("web.communities.application-questions.default"), 200
        )
        CannedFeedURLProtocol.handlers[base + "/applications"] = (
            ApiFixtureLoader.data("web.communities.applications.default"), 200
        )
        let model = CommunityDetailViewModel(
            client: client, slug: slug, initialTab: tab, isAdministrator: true, isApplicationFormRoute: form
        )
        await model.load()
        XCTAssertEqual(model.state, .loaded)
        XCTAssertEqual(model.rowPagination.items.map(\.id), ["application-1"])
        XCTAssertTrue(CannedFeedURLProtocol.capturedURLs.contains {
            $0.path == base + "/applications" && $0.query?.contains("status=pending") == true
        })
    }

    func testApprovedAndRejectedApplicationsHaveNoReviewRowsOrActions() async throws {
        let client = try makeClient()
        let model = CommunityDetailViewModel(
            client: client,
            slug: "builders",
            initialTab: .applications,
            isAdministrator: true
        )
        for status in ["approved", "rejected"] {
            CannedFeedURLProtocol.handlers[applicationsPath] = try (applicationFixture(status: status), 200)
            let page = try await model.loadApplicationRows(client: client, after: nil)
            XCTAssertTrue(page.items.isEmpty)
            model.rowPagination.reset(items: page.items)
            let controls = CommunityApplicationReviewControls(
                viewModel: model,
                isSignedIn: true,
                showSignIn: {},
                applicationId: "application-1"
            )
            XCTAssertThrowsError(try controls.inspect().find(ViewType.Picker.self))
            XCTAssertTrue(try controls.inspect().find(button: "Approve").isDisabled())
            XCTAssertTrue(try controls.inspect().find(button: "Reject").isDisabled())
            await model.approveApplication(applicationId: "application-1")
            await model.rejectApplication(applicationId: "application-1", reason: "Already reviewed")
        }
        XCTAssertFalse(CannedFeedURLProtocol.capturedMethods.contains("PATCH"))
        XCTAssertTrue(CannedFeedURLProtocol.capturedURLs.allSatisfy {
            $0.query?.contains("status=pending") == true
        })
    }

    func testSuccessfulReviewReloadRemovesRowAndPreventsAnotherReview() async throws {
        let client = try makeClient()
        let model = CommunityDetailViewModel(
            client: client, slug: "builders", initialTab: .applications, isAdministrator: true
        )
        CannedFeedURLProtocol.handlers[applicationsPath] = try (applicationFixture(status: "pending"), 200)
        let page = try await model.loadApplicationRows(client: client, after: nil)
        model.rowPagination.reset(items: page.items)
        let controls = CommunityApplicationReviewControls(
            viewModel: model,
            isSignedIn: true,
            showSignIn: {},
            applicationId: "application-1"
        )
        XCTAssertFalse(try controls.inspect().find(button: "Approve").isDisabled())
        CannedFeedURLProtocol.handlers[applicationsPath + "/application-1"] = (Data("{}".utf8), 200)
        CannedFeedURLProtocol.handlers["/api/v1/communities/builders"] = (
            ApiFixtureLoader.data("web.communities.show.default"), 200
        )
        CannedFeedURLProtocol.handlers["/api/v1/communities/builders/list-items/counts"] = (
            ApiFixtureLoader.data("web.communities.list-items.counts.default"), 200
        )
        CannedFeedURLProtocol.handlers["/api/v1/communities/builders/application-questions"] = (
            ApiFixtureLoader.data("web.communities.application-questions.default"), 200
        )
        CannedFeedURLProtocol.handlers[applicationsPath] = try (applicationFixture(status: "approved"), 200)

        await model.approveApplication(applicationId: "application-1")

        XCTAssertEqual(model.state, .loaded)
        XCTAssertTrue(model.rowPagination.items.isEmpty)
        XCTAssertTrue(try controls.inspect().find(button: "Approve").isDisabled())
        XCTAssertTrue(try controls.inspect().find(button: "Reject").isDisabled())
        await model.approveApplication(applicationId: "application-1")
        await model.rejectApplication(applicationId: "application-1", reason: "Already reviewed")
        XCTAssertEqual(CannedFeedURLProtocol.capturedMethods.filter { $0 == "PATCH" }.count, 1)
    }

    private var applicationsPath: String {
        "/api/v1/communities/builders/applications"
    }

    private func applicationFixture(status: String) throws -> Data {
        let fixture = ApiFixtureLoader.data("web.communities.applications.default")
        var object = try XCTUnwrap(JSONSerialization.jsonObject(with: fixture) as? [String: Any])
        var summaries = try XCTUnwrap(object["community_application_summaries"] as? [String: [String: Any]])
        summaries["application-1"]?["status"] = status
        object["community_application_summaries"] = summaries
        return try JSONSerialization.data(withJSONObject: object)
    }
}
