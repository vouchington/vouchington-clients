import Foundation
import SwiftUI
import ViewInspector
import VouchaAPI
import VouchaDesignSystem
@testable import VouchaFeatures
import XCTest

@MainActor
final class NativePublicLandingItemsTests: NativeRouteSurfaceViewModelTestCase {
    func testPublicPageRendersOwnerHtmlAndClearsItWhenRemoved() async throws {
        let model = try makeModel(signedIn: false)
        var body = try XCTUnwrap(JSONSerialization.jsonObject(with: publicPageData()) as? [String: Any])
        body["user"] = ["username": "alice", "markdown": "**Raw markdown**"]
        let path = "/api/v1/users/alice/landing-pages/bonus"
        for html in ["<p>Reader biography</p>", nil] {
            body["user_bio_html"] = html ?? NSNull() as Any
            CannedFeedURLProtocol.handlers[path] = try (JSONSerialization.data(withJSONObject: body), 200)
            model.state = .idle
            await model.load()
            let page = try XCTUnwrap(model.publicLandingPage)
            let screen = NativePublicLandingItemsSurface(page: page, viewModel: model, onNavigate: { _ in })
            XCTAssertThrowsError(try screen.inspect().find(text: "**Raw markdown**"))
            if html != nil {
                let content = try screen.inspect().find(ViewType.View<NativeHtmlContent>.self)
                let rendered = try content.find(ViewType.Text.self).string()
                XCTAssertEqual(rendered.trimmingCharacters(in: .whitespacesAndNewlines), "Reader biography")
            } else {
                XCTAssertThrowsError(try screen.inspect().find(ViewType.View<NativeHtmlContent>.self))
            }
        }
    }

    func testRenderedReviewAndGroupedMemberActivateNativeRouteAndExactClickBody() async throws {
        let model = try makeModel()
        let page = try await loadPage(model)
        var navigations: [String] = []
        let sut = NativePublicLandingItemsSurface(page: page, viewModel: model, onNavigate: { navigations.append($0) })
        let review = try sut.inspect()
            .find(viewWithAccessibilityIdentifier: "landing-item-00000000-0000-7000-8000-000000000012").button()
        try review.tap()
        await settleProductSignals(model)
        try review.tap()
        await settleProductSignals(model)
        let group = try sut.inspect()
            .find(viewWithAccessibilityIdentifier: "landing-item-00000000-0000-7000-8000-000000000014")
            .button()
        try group.tap()
        await settleProductSignals(model)
        let clicks = try clickBodies()
        XCTAssertEqual(clicks.count, 3)
        XCTAssertEqual(clicks[0], ["target_id": "00000000-0000-7000-8000-000000000012"])
        XCTAssertEqual(clicks[1], clicks[0])
        XCTAssertEqual(
            clicks[2],
            [
                "target_id": "00000000-0000-7000-8000-000000000013",
                "group_member_id": "00000000-0000-7000-8000-000000000014"
            ]
        )
        XCTAssertEqual(navigations.count, 3)
        XCTAssertTrue(navigations.allSatisfy { $0.hasPrefix("/review/") })
    }

    func testRenderedExternalTargetsTrackParentAndGroupMember() async throws {
        let model = try makeModel()
        let page = try await loadPage(model)
        var opened: [URL] = []
        let sut = NativePublicLandingItemsSurface(
            page: page, viewModel: model, onNavigate: { _ in XCTFail("Unexpected navigation") },
            onOpenExternal: { opened.append($0) }
        )
        for id in [
            "00000000-0000-7000-8000-000000000011",
            "00000000-0000-7000-8000-000000000017",
            "00000000-0000-7000-8000-000000000016",
            "00000000-0000-7000-8000-000000000015"
        ] {
            try sut.inspect().find(viewWithAccessibilityIdentifier: "landing-item-\(id)").button().tap()
            await settleProductSignals(model)
        }
        let clicks = try clickBodies()
        XCTAssertEqual(opened.count, 4)
        XCTAssertEqual(clicks.map { $0["target_id"] }, [
            "00000000-0000-7000-8000-000000000011", "00000000-0000-7000-8000-000000000017",
            "00000000-0000-7000-8000-000000000016",
            "00000000-0000-7000-8000-000000000013"
        ])
        XCTAssertEqual(clicks.last?["group_member_id"], "00000000-0000-7000-8000-000000000015")
        XCTAssertThrowsError(try sut.inspect()
            .find(viewWithAccessibilityIdentifier: "landing-item-00000000-0000-7000-8000-000000000013"))
    }

    func testSignedOutRenderedActivationNavigatesWithoutClick() async throws {
        let model = try makeModel(signedIn: false)
        let page = try await loadPage(model)
        var navigated = false
        let sut = NativePublicLandingItemsSurface(page: page, viewModel: model, onNavigate: { _ in navigated = true })
        try sut.inspect().find(viewWithAccessibilityIdentifier: "landing-item-00000000-0000-7000-8000-000000000012")
            .button().tap()
        await settleProductSignals(model)
        XCTAssertTrue(navigated)
        XCTAssertTrue(try clickBodies().isEmpty)
    }

    func testGroupHeadingAndInvalidExternalLinkHaveNoActivation() async throws {
        let model = try makeModel()
        var object = try XCTUnwrap(try JSONSerialization
            .jsonObject(with: publicPageData())
            as? [String: Any])
        var pageObject = try XCTUnwrap(object["landing_page"] as? [String: Any])
        pageObject["items"] = [["id": "unsafe", "type": "link", "label": "Invalid", "url": "javascript:alert(1)"]]
        object["landing_page"] = pageObject
        CannedFeedURLProtocol.handlers["/api/v1/users/alice/landing-pages/bonus"] = try (
            JSONSerialization.data(withJSONObject: object), 200
        )
        await model.load()
        let page = try XCTUnwrap(model.publicLandingPage)
        let sut = NativePublicLandingItemsSurface(
            page: page,
            viewModel: model,
            onNavigate: { _ in XCTFail("Unexpected navigation") }
        )
        XCTAssertThrowsError(try sut.inspect().find(viewWithAccessibilityIdentifier: "landing-item-unsafe"))
        await settleProductSignals(model)
        XCTAssertTrue(try clickBodies().isEmpty)
    }

    func testSignalCapacityDropsExcessWithoutWaitingAndInvalidationFencesOldModel() async throws {
        let model = try makeModel()
        let path = "/api/v1/events"
        CannedFeedURLProtocol.suspendResponse(path: path)
        let barrier = CannedFeedURLProtocol.requestBarrier(path: path, method: "POST")
        for _ in 0 ..< 101 {
            model.recordPublicLandingItemClick(
                landingPageId: "00000000-0000-7000-8000-000000000010",
                itemId: "00000000-0000-7000-8000-000000000012"
            )
        }
        XCTAssertEqual(model.productQueue.pendingProductEvents.count, 100)
        _ = try await barrier.wait()
        model.invalidateProductSignals()
        model.recordPublicLandingItemClick(
            landingPageId: "00000000-0000-7000-8000-000000000010",
            itemId: "00000000-0000-7000-8000-000000000012"
        )
        CannedFeedURLProtocol.releaseResponse(path: path)
        await settleProductSignals(model)
        XCTAssertNil(model.productQueue.productSignalTask)
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(path), 1)
        XCTAssertEqual(try clickBodies().count, 100)
    }

    func testNewActivationRecordsVisitAgainButReloadDoesNot() async throws {
        let model = try makeModel()
        model.beginProductSurfaceActivation()
        _ = try await loadPage(model)
        model.beginProductSurfaceActivation()
        _ = try await loadPage(model)
        XCTAssertEqual(CannedFeedURLProtocol.capturedRequests.filter { $0.url.path.hasSuffix("/events") }.count, 1)
        model.endProductSurfaceActivation()
        model.beginProductSurfaceActivation()
        _ = try await loadPage(model)
        XCTAssertEqual(CannedFeedURLProtocol.capturedRequests.filter { $0.url.path.hasSuffix("/events") }.count, 2)
    }

    func testDisappearanceKeepsAlreadyDispatchedClick() async throws {
        let model = try makeModel()
        let path = "/api/v1/events"
        CannedFeedURLProtocol.suspendResponse(path: path)
        let barrier = CannedFeedURLProtocol.requestBarrier(path: path, method: "POST")
        model.recordPublicLandingItemClick(
            landingPageId: "00000000-0000-7000-8000-000000000010",
            itemId: "00000000-0000-7000-8000-000000000012"
        )
        _ = try await barrier.wait()
        model.endProductSurfaceActivation()
        XCTAssertNotNil(model.productQueue.productSignalTask)
        CannedFeedURLProtocol.releaseResponse(path: path)
        await settleProductSignals(model)
        XCTAssertEqual(try clickBodies(), [["target_id": "00000000-0000-7000-8000-000000000012"]])
        XCTAssertNil(model.productQueue.productSignalTask)
    }

    func testPublicEnvelopeRequiresUserButAllowsMissingOrNullUsername() throws {
        let decoder = JSONDecoder()
        decoder.keyDecodingStrategy = .convertFromSnakeCase
        decoder.dateDecodingStrategy = .iso8601
        var object = try XCTUnwrap(JSONSerialization.jsonObject(with: publicPageData()) as? [String: Any])
        XCTAssertNoThrow(try decoder.decode(NativePublicLandingPageResponse.self, from: publicPageData()))
        object.removeValue(forKey: "user")
        XCTAssertThrowsError(try decoder.decode(
            NativePublicLandingPageResponse.self, from: JSONSerialization.data(withJSONObject: object)
        ))
        for owner in [[:], ["username": NSNull()]] as [[String: Any]] {
            object["user"] = owner
            let response = try decoder.decode(
                NativePublicLandingPageResponse.self, from: JSONSerialization.data(withJSONObject: object)
            )
            XCTAssertNil(response.user.username)
        }
    }

}

private extension NativePublicLandingItemsTests {
    func loadPage(_ model: NativeRouteSurfaceViewModel) async throws -> NativePublicLandingPage {
        CannedFeedURLProtocol.handlers["/api/v1/users/alice/landing-pages/bonus"] = try (
            publicPageData(), 200
        )
        await model.load()
        await settleProductSignals(model)
        return try XCTUnwrap(model.publicLandingPage)
    }

    func publicPageData() throws -> Data {
        let data = ApiFixtureLoader.data("native.landing-page-detail.default")
        var json = String(decoding: data, as: UTF8.self)
        // This owner fixture uses symbolic IDs. The public events contract requires UUIDs.
        for (symbol, id) in [
            "landing-page-1": "00000000-0000-7000-8000-000000000010",
            "item-profile-1": "00000000-0000-7000-8000-000000000011",
            "item-review-1": "00000000-0000-7000-8000-000000000012",
            "item-topic-group-1": "00000000-0000-7000-8000-000000000013",
            "group-entry-review-1": "00000000-0000-7000-8000-000000000014",
            "group-entry-referral-1": "00000000-0000-7000-8000-000000000015",
            "item-link-1": "00000000-0000-7000-8000-000000000016",
            "item-referral-1": "00000000-0000-7000-8000-000000000017"
        ] {
            json = json.replacingOccurrences(of: symbol, with: id)
        }
        var object = try XCTUnwrap(JSONSerialization.jsonObject(with: Data(json.utf8)) as? [String: Any])
        object["user"] = ["username": "alice"]
        return try JSONSerialization.data(withJSONObject: object)
    }

    func makeModel(signedIn: Bool = true) throws -> NativeRouteSurfaceViewModel {
        let route = try XCTUnwrap(NativeRouteCatalog.matchingRoute(for: "/landing/alice/bonus"))
        return try NativeRouteSurfaceViewModel(
            entry: route.entry, client: makeClient(), routeMatch: route.match, isSignedIn: signedIn
        )
    }

    func clickBodies() throws -> [[String: String]] {
        let requests = CannedFeedURLProtocol.capturedRequests.filter { $0.url.path == "/api/v1/events" }
        return try requests.flatMap { request -> [[String: String]] in
            let data = try Data(XCTUnwrap(request.body).utf8)
            let batch = try JSONDecoder().decode([String: [[String: String]]].self, from: data)
            return try XCTUnwrap(batch["events"]).filter { $0["type"] == "click" }.map { item in
                XCTAssertEqual(item["page_kind"], "landing_page")
                XCTAssertEqual(item["page_id"], "00000000-0000-7000-8000-000000000010")
                XCTAssertEqual(item["target_kind"], "item")
                return item.filter { ["target_id", "group_member_id"].contains($0.key) }
            }
        }
    }
}
