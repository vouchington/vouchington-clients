#if os(macOS)
    import Observation
    import SwiftUI
    import ViewInspector
    @testable import VouchaFeatures
    import XCTest

    @MainActor
    final class DeliveryReportChallengeTests: NativeRouteSurfaceViewModelTestCase {
        private let path = "/api/v1/reports"
        private let first = DeliveryNote(deliveryId: "first", senderId: "sender", text: "Note")
        private struct ChallengeProbe: View {
            @Environment(\.dismiss) private var dismiss
            let ready: (DismissAction) -> Void
            var body: some View {
                Text("Verify").onAppear { ready(dismiss) }
            }
        }

        func testSheetRequiresVerificationBeforeSending() async throws {
            try await exerciseChallenge(cancel: false)
        }

        func testDismissingChallengeLeavesReportUnsent() async throws {
            try await exerciseChallenge(cancel: true)
        }

        private func exerciseChallenge(cancel: Bool) async throws {
            let reports = try DeliveryNoteReports(client: makeClient())
            CannedFeedURLProtocol.handlers[path] = (Data(), 204)
            let disappeared = expectation(description: "Verification dismissed")
            let appeared = expectation(description: "Verification presented")
            var dismiss: DismissAction?
            var deliver: ((String) -> Void)?
            var sheet = DeliveryNoteReportSheet(note: first, reports: reports) { completion in
                ChallengeProbe { action in
                    dismiss = action
                    deliver = completion
                    appeared.fulfill()
                }.onDisappear { disappeared.fulfill() }
            }
            var activate: (() throws -> Void)?
            let mounted = sheet.on(\.inspectionDidAppear) { inspection in
                activate = {
                    let button = try inspection.find(ViewType.Form.self).toolbar().item(1).button()
                    XCTAssertEqual(try button.labelView().text().string(), "Continue")
                    try button.tap()
                }
            }
            let controller = NSHostingController(rootView: sheet)
            let window = NSWindow(contentViewController: controller)
            window.isReleasedWhenClosed = false
            window.makeKeyAndOrderFront(nil)
            defer { window.close() }
            await fulfillment(of: [mounted], timeout: 3)
            try XCTUnwrap(activate)()
            await fulfillment(of: [appeared], timeout: 3)
            let verify = try XCTUnwrap(deliver)
            XCTAssertTrue(CannedFeedURLProtocol.capturedRequests.isEmpty)
            if cancel {
                try XCTUnwrap(dismiss)()
                await fulfillment(of: [disappeared], timeout: 3)
                XCTAssertFalse(reports.isPending(first))
                XCTAssertFalse(reports.isReported(first))
                XCTAssertTrue(CannedFeedURLProtocol.capturedRequests.isEmpty)
                return
            }
            let saved = expectation(description: "Report confirmed")
            withObservationTracking {
                _ = reports.isReported(first)
            } onChange: {
                saved.fulfill()
            }
            verify("challenge")
            verify("duplicate")
            await fulfillment(of: [saved], timeout: 3)
            await fulfillment(of: [disappeared], timeout: 3)
            XCTAssertTrue(reports.isReported(first))
            XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(path), 1)
        }
    }
#endif
