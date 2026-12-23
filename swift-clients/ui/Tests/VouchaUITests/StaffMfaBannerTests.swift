import Foundation
import ViewInspector
@testable import VouchaAPI
@testable import VouchaAuth
@testable import VouchaCore
@testable import VouchaFeatures
import VouchaLocalization
import XCTest

@MainActor
final class StaffMfaBannerTests: XCTestCase {
    override func setUp() {
        super.setUp()
        CannedFeedURLProtocol.handlers = [:]
    }

    func testShowsTheCatalogTextsAndOpensSignInSettings() async throws {
        let sessionManager = await signedIn(overrides: ["staff_mfa_required": true])
        var targets: [String] = []
        let banner = try StaffMfaBanner(sessionManager: sessionManager) { targets.append($0) }.inspect()

        for key in [UiMessageKey.sharedStaffMfaBannerTitle, .sharedStaffMfaBannerBody] {
            XCTAssertNoThrow(try banner.find(text: UiMessages.string(key, locale: .init(identifier: "en"))))
        }
        try banner.find(button: UiMessages.string(.sharedStaffMfaBannerLink, locale: .init(identifier: "en")))
            .tap()

        XCTAssertEqual(targets, ["/my/identity"])
        XCTAssertNotNil(NativeRouteCatalog.matchingRoute(for: StaffMfaBanner.settingsTargetPath))
    }

    func testStaysHiddenWithoutATrueField() async throws {
        for overrides: [String: Any] in [[:], ["staff_mfa_required": false]] {
            let sessionManager = await signedIn(overrides: overrides)
            let banner = StaffMfaBanner(sessionManager: sessionManager) { _ in }

            XCTAssertThrowsError(try banner.inspect().find(ViewType.Button.self))
        }
    }

    private func signedIn(overrides: [String: Any]) async -> SessionManager {
        CannedFeedURLProtocol.handlers["/api/v1/my/identity"] = (
            PrivateUserTestFixture.identityEnvelope(overrides: overrides),
            200
        )
        let sessionManager = SessionManager(client: APIClient(
            config: AppConfig(baseURL: URL(string: "http://localhost:2999")!, turnstileSiteKey: "test-site-key"),
            cookieStorage: HTTPCookieStorage(),
            protocolClasses: [CannedFeedURLProtocol.self]
        ))
        _ = await sessionManager.refresh()
        XCTAssertTrue(sessionManager.isSignedIn)
        return sessionManager
    }
}
