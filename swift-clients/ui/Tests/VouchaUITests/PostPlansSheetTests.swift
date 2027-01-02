import SwiftUI
import ViewInspector
@testable import VouchaAPI
@testable import VouchaFeatures
import VouchaLocalization
import XCTest

@MainActor
final class PostPlansSheetTests: NativeRouteSurfaceViewModelTestCase {
    func testDoneReturnsToTheMountedDraftWithoutResubmittingOrMovingTheDeadline() async throws {
        CannedFeedURLProtocol.handlers["/api/v1/content-limits"] = (
            ApiFixtureLoader.data("native.content-limits.default"), 200
        )
        let path = "/api/v1/posts"
        CannedFeedURLProtocol.handlers[path] = (ApiFixtureLoader.data("native.posts.create.quota"), 429)
        let composer = try NativePostComposeSurface(client: makeClient())
        try await ViewHosting.host(composer) {
            let stack = try composer.inspect().vStack()
            try stack.find(ViewType.TextField.self).setInput("Travel plans")
            try stack.find(NativeMarkdownEditor.self).actualView().markdown = "Where should we go? #travel"
            let model = try stack.find(NativePostTypeSpecificFields.self).actualView().viewModel
            model.turnstileToken = "test-token"
            await model.publish()
            let deadline = try XCTUnwrap(model.postingLimit?.retryAt)
            let refused = try composer.inspect().vStack()
            // The first sheet belongs to the verification challenge.
            XCTAssertThrowsError(try refused.sheet(1))
            try refused.find(button: uiEnglish(.nativeSwiftTagManagementViewPlans)).tap()
            XCTAssertTrue(model.showingPlans)
            let activeStack = try composer.inspect().vStack()
            let sheet = try activeStack.sheet(1)
            let destination = try sheet.find(NativeRouteDestinationView.self)
            XCTAssertEqual(try destination.actualView().entry.destinationIdentifier, .plans)
            try destination.toolbar().item().find(button: uiEnglish(.nativeSwiftCommonDone)).tap()

            let returned = try composer.inspect().vStack()
            XCTAssertFalse(model.showingPlans)
            XCTAssertThrowsError(try returned.sheet(1))
            XCTAssertEqual(try returned.find(ViewType.TextField.self).input(), "Travel plans")
            let editor = try returned.find(NativeMarkdownEditor.self).actualView()
            XCTAssertEqual(editor.markdown, "Where should we go? #travel")
            let restored = try returned.find(NativePostTypeSpecificFields.self).actualView().viewModel
            XCTAssertEqual(restored.postingLimit?.retryAt, deadline)
            XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(path), 1)
        }
    }
}
