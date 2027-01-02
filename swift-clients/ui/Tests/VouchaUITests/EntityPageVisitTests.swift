import Foundation
@testable import VouchaFeatures
import VouchaModels
import XCTest

@MainActor
final class EntityPageVisitTests: NativeRouteSurfaceViewModelTestCase {
    private let id = "00000000-0000-7000-8000-000000000001"

    private func events() throws -> [[String: String]] {
        try CannedFeedURLProtocol.capturedRequests.filter { $0.url.path == "/api/v1/events" }.flatMap {
            XCTAssertEqual($0.method, "POST")
            let data = try Data(XCTUnwrap($0.body).utf8)
            return try JSONDecoder().decode([String: [[String: String]]].self, from: data)["events"] ?? []
        }
    }

    func testTopicAndProfileReportResolvedIdsOnceWithoutRouteText() async throws {
        for (path, request, kind, body) in [
            (
                "/topic/swift",
                "/api/v1/topics/swift",
                "topic",
                #"{"topic":{"id":"\#(id)","name":"Swift","slug":"swift","description":"Topic"}}"#
            ),
            (
                "/user/alice",
                "/api/v1/users/alice",
                "user",
                #"{"user":{"id":"\#(id)","username":"alice","name":"Alice","description":"Profile"},"profile_links":[]}"#
            )
        ] {
            CannedFeedURLProtocol.reset()
            CannedFeedURLProtocol.handlers[request] = (Data(body.utf8), 200)
            let route = try XCTUnwrap(NativeRouteCatalog.matchingRoute(for: path))
            let model = try NativeRouteSurfaceViewModel(
                entry: route.entry, client: makeClient(), routeMatch: route.match, isSignedIn: true
            )
            model.beginProductSurfaceActivation()
            await model.load()
            await settleProductSignals(model)
            await model.load()
            await settleProductSignals(model)
            let visit = ["type": "page_view", "page_kind": kind, "page_id": id]
            XCTAssertEqual(try events(), [visit])
            model.endProductSurfaceActivation()
            model.beginProductSurfaceActivation()
            model.beginProductSurfaceActivation()
            await model.load()
            await settleProductSignals(model)
            XCTAssertEqual(try events(), [visit, visit])
        }
    }

    func testSourceReactivationUsesTheResolvedTopicInsteadOfTheSlug() async throws {
        let data = ApiFixtureLoader.data("swift.rss-feeds.default")
        let body = String(decoding: data, as: UTF8.self).replacingOccurrences(of: "topic-1", with: id)
        CannedFeedURLProtocol.handlers["/api/v1/rss-feeds"] = (Data(body.utf8), 200)
        let route = try XCTUnwrap(NativeRouteCatalog.matchingRoute(for: "/source/test-topic"))
        let model = try NativeRouteSurfaceViewModel(
            entry: route.entry, client: makeClient(), routeMatch: route.match, isSignedIn: true
        )
        for count in 1 ... 2 {
            model.beginProductSurfaceActivation()
            await model.load()
            await model.load()
            await settleProductSignals(model)
            let topics = try events().filter { $0["page_kind"] == "topic" }
            XCTAssertEqual(topics.compactMap { $0["page_id"] }, Array(repeating: id, count: count))
            model.endProductSurfaceActivation()
        }
    }

    func testThreadRefreshDoesNotCountAgainAndGuestDoesNotReport() async throws {
        let decoder = JSONDecoder()
        decoder.dateDecodingStrategy = .iso8601
        decoder.keyDecodingStrategy = .convertFromSnakeCase
        let response = try decoder.decode(
            PostEnvelope.self, from: ApiFixtureLoader.data("native.comments.post-detail.default")
        )
        for signedIn in [false, true] {
            let model = try NativeCommentThreadViewModel(
                client: makeClient(), rootPostId: "post-slug", isSignedIn: signedIn
            )
            model.beginThreadActivation()
            model.apply(detailResponse: response)
            model.apply(detailResponse: response)
            await model.pageEvents.productSignalTask?.value
            let visit = ["type": "page_view", "page_kind": "post", "page_id": response.post.id]
            XCTAssertEqual(try events(), signedIn ? [visit] : [])
            model.endThreadActivation()
            model.apply(detailResponse: response)
            await model.pageEvents.productSignalTask?.value
            XCTAssertEqual(try events(), signedIn ? [visit] : [])
            CannedFeedURLProtocol.handlers["/api/v1/posts/post-slug"] = (Data(), 503)
            model.beginThreadActivation()
            await model.loadThread()
            guard case .error = model.threadState else { return XCTFail("Expected failed reload") }
            XCTAssertEqual(model.rootPost?.id, response.post.id)
            await model.pageEvents.productSignalTask?.value
            XCTAssertEqual(try events(), signedIn ? [visit, visit] : [])
            model.apply(detailResponse: response)
            await model.pageEvents.productSignalTask?.value
            XCTAssertEqual(try events(), signedIn ? [visit, visit] : [])
        }
    }
}
