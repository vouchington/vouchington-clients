#if os(macOS)
    import Foundation
    import XCTest

    final class MacOSSidebarFeedTests: XCTestCase {
        override func setUp() {
            super.setUp()
            continueAfterFailure = false
        }

        func testVideoFeedSurvivesSidebarNavigation() throws {
            let fixture = try VideoFeedLaunchFixture.load()
            let app = XCUIApplication()
            app.launchArguments = [
                "--ui-testing-feed-flow",
                "-AppleLanguages", "(en)",
                "-AppleLocale", "en_US"
            ]
            app.launchEnvironment["VOUCHA_API_BASE_URL"] = "https://ui-testing.voucha.invalid"
            app.launchEnvironment["VOUCHA_DISABLE_APP_ATTEST"] = "1"
            app.launchEnvironment["VOUCHA_UI_TESTING_FEED_RESPONSE_BASE64"] = fixture.feed
                .base64EncodedString()
            app.launchEnvironment["VOUCHA_UI_TESTING_IDENTITY_RESPONSE_BASE64"] = fixture.identity
                .base64EncodedString()
            try LaunchSmokeFixtures.configureSession(in: app)
            app.launch()
            app.activate()

            XCTAssertTrue(app.descendants(matching: .any)["root-shell"].waitForExistence(timeout: 20))
            LaunchSmokeSidebar.click("Videos", in: app)
            let title = LaunchSmokeSidebar.visibleText(fixture.title, in: app)
            XCTAssertTrue(title.waitForExistence(timeout: 20))

            LaunchSmokeSidebar.click("News", in: app)
            XCTAssertTrue(title.waitForNonExistence(timeout: 10))
            LaunchSmokeSidebar.click("Videos", in: app)
            XCTAssertTrue(title.waitForExistence(timeout: 20))
        }
    }
#endif
