#if os(iOS)
    import Foundation
    import XCTest

    final class FeedFlowTests: LaunchSmokeTestCase {
        private struct Fixtures {
            let feed: Data
            let identity: Data
            let title: String
        }

        func testVideoFeedLoadsCanonicalRowAndSurvivesTabNavigation() throws {
            let fixture = try loadFixtures()
            let app = XCUIApplication()
            app.launchArguments = ["--ui-testing-feed-flow", "-AppleLanguages", "(en)", "-AppleLocale", "en_US"]
            app.launchEnvironment["VOUCHA_API_BASE_URL"] = "https://ui-testing.voucha.invalid"
            app.launchEnvironment["VOUCHA_UI_TESTING_FEED_RESPONSE_BASE64"] = fixture.feed.base64EncodedString()
            app.launchEnvironment["VOUCHA_UI_TESTING_IDENTITY_RESPONSE_BASE64"] = fixture.identity.base64EncodedString()
            try LaunchSmokeFixtures.configureSession(in: app)
            app.launch()

            waitForLaunchReadiness(of: app.otherElements["root-shell"])
            let videos = app.tabBars.buttons["Videos"]
            XCTAssertTrue(videos.waitForExistence(timeout: 10))
            selectVideos(videos, in: app)
            XCTAssertTrue(app.staticTexts[fixture.title].firstMatch.waitForExistence(timeout: 20))

            let news = app.tabBars.buttons["News"]
            news.tap()
            let selection = pollThroughSnapshotStalls(
                "News tab selection wait",
                timeout: LaunchSmokeTiming.interaction
            ) {
                news.isSelected
            }
            guard selection.satisfied else {
                XCTFail("News was not selected after the tap. \(LaunchSmokeTiming.visibleText(in: app))")
                return
            }
            selectVideos(videos, in: app)
            XCTAssertTrue(app.staticTexts[fixture.title].firstMatch.waitForExistence(timeout: 10))
        }

        /// Selecting a tab is idempotent, so one lost tap is retried. In CI run 52620662837 the
        /// Simulator stalled for 35 s before the tap, the app never received it, and the feed was
        /// blamed for a row that News could not show. A second lost tap fails the test.
        private func selectVideos(_ videos: XCUIElement, in app: XCUIApplication) {
            for attempt in 1 ... 2 {
                videos.tap()
                let selection = pollThroughSnapshotStalls(
                    "Videos tab selection wait",
                    timeout: LaunchSmokeTiming.interaction
                ) {
                    videos.isSelected
                }
                if selection.satisfied { return }
                XCTContext.runActivity(named: "Videos tap \(attempt) did not select the tab") { _ in }
            }
            XCTFail("Videos was not selected after two taps. \(LaunchSmokeTiming.visibleText(in: app))")
        }

        private func loadFixtures() throws -> Fixtures {
            let contract = try LaunchSmokeFixtures.manifest()
            let identity = try LaunchSmokeFixtures.fixtureData(
                id: "swift.my.identity.default",
                path: "/api/v1/my/identity",
                query: [:], root: contract.root, fixtures: contract.fixtures
            )
            let feed = try LaunchSmokeFixtures.fixtureData(
                id: "swift.rss-feed-items.feed.default",
                path: "/api/v1/feeds/rss_feed_items/any",
                query: ["limit": "20", "media_type": "video"], root: contract.root, fixtures: contract.fixtures
            )
            let body = try XCTUnwrap(JSONSerialization.jsonObject(with: feed) as? [String: Any])
            let results = try XCTUnwrap(body["results"] as? [[String: Any]])
            let itemID = try XCTUnwrap(results.first?["id"] as? String)
            let items = try XCTUnwrap(body["rss_feed_items"] as? [String: [String: Any]])
            let title = try XCTUnwrap(items[itemID]?["title"] as? String)
            _ = try XCTUnwrap(title.isEmpty ? nil : title)
            return Fixtures(feed: feed, identity: identity, title: title)
        }
    }
#endif
