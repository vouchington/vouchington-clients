import Foundation
import SwiftUI
import ViewInspector
import VouchaAPI
@testable import VouchaCore
@testable import VouchaFeatures
import VouchaLocalization
import VouchaModels
import VouchaTestSupport
import XCTest

extension NativeChatMCPAccountFactTests {
    func testOnlyValidatedMarkAllCountsDescribeThisCallAndQueuedWork() throws {
        for (name, count, queued) in [("empty", 0, false), ("complete", 2, false), ("queued", 100, true)] {
            let fixture = try NativeChatMCPHTTPFixture("native.mcp.mark-notifications-read.all-" + name)
            let fact = try XCTUnwrap(fixture.builtInFact)
            XCTAssertEqual(fact, .notificationsMarked(count: count, queued: queued))
            let texts = try renderedTexts(fact)
            XCTAssertTrue(texts.contains("Notifications marked as read in this call"))
            XCTAssertTrue(texts.contains(String(count)))
            XCTAssertEqual(texts.contains("More notifications are queued to be marked as read."), queued)
        }
        for count in [DecodedJSONValue.integer(-1), .number(1.25), .string("1"), .integer(2_147_483_648)] {
            XCTAssertNil(NativeChatMCPFact.make(
                tool: "mark_notifications_read", option: .string("all"),
                content: .object(["success": .bool(true), "marked_read": count, "has_more": .bool(false)])
            ))
        }
        XCTAssertNil(NativeChatMCPFact.make(
            tool: "mark_notifications_read", option: .string("one"),
            content: .object(["success": .bool(true), "marked_read": .integer(1), "has_more": .bool(false)])
        ))
    }

    func testSingleNotificationReceiptsRequireTheSelectedCallAndOnlySuccess() throws {
        let read = try XCTUnwrap(NativeChatMCPHTTPFixture("native.mcp.mark-notifications-read.one").builtInFact)
        let deletion = try XCTUnwrap(NativeChatMCPHTTPFixture("native.mcp.delete-notification").builtInFact)
        XCTAssertEqual(read, .notificationRead)
        XCTAssertEqual(deletion, .notificationDeletionQueued)
        XCTAssertTrue(try renderedTexts(read).contains(uiEnglish(.nativeMcpFactsNotificationsRead)))
        XCTAssertTrue(try renderedTexts(deletion).contains(uiEnglish(.nativeMcpFactsNotificationsDeletionQueued)))
        let input = DecodedJSONValue.object(["notification_id": .string(UUID().uuidString)])
        XCTAssertNil(NativeChatMCPFact.make(
            tool: "mark_notifications_read", option: .string("one"), arguments: input,
            content: .object(["success": .bool(true), "marked_read": .integer(1)])
        ))
        XCTAssertNil(NativeChatMCPFact.make(
            tool: "delete_notification", option: nil, arguments: input, content: .object(["success": .bool(false)])
        ))
        XCTAssertNil(NativeChatMCPFact.make(
            tool: "delete_notification", option: nil, arguments: .object(["notification_id": .string("invalid")]),
            content: .object(["success": .bool(true)])
        ))
    }

    func testInvalidCommunityCountsRejectTheWholeFact() throws {
        for invalid in [-1, 1.5, NSNull(), true] as [Any] {
            let counts = try value([
                "success": true, "topic": 1, "rss_feed": 2, "post": 3, "url_hostname": 4, "url": invalid
            ])
            XCTAssertNil(NativeChatMCPFact.make(
                tool: "read_community",
                option: .string("list_item_counts"),
                content: counts
            ))
        }
    }

    func testUnreadNeedsBothCountAndCapFlag() throws {
        let invalid: [[String: Any]] = [
            ["success": true, "unread_count": -1, "unread_count_capped": false],
            ["success": true, "unread_count": 1],
            ["success": true, "unread_count": "1", "unread_count_capped": false]
        ]
        for result in invalid {
            XCTAssertNil(try NativeChatMCPFact.make(
                tool: "read_my_notifications", option: .string("unread"), content: value(result)
            ))
        }
    }

    func testDomainRejectsMalformedOrUnsuccessfulResults() throws {
        XCTAssertNil(try NativeChatMCPHTTPFixture("native.mcp.get-domain-ratings.missing").builtInFact)
        func read(
            _ host: String = "Site-1.example", id: String = "0198ffff-0000-7000-8000-000000000031",
            up: Any = 7, down: Any = 2, score: Any = -4.5
        ) throws -> NativeChatMCPFact? {
            try NativeChatMCPFact.make(tool: "get_domain_ratings", option: nil, content: value([
                "success": true, "hostname": host, "hostname_id": id,
                "domain_trust": ["votes_count_up": up, "votes_count_down": down, "votes_score_net": score]
            ]))
        }

        guard case let .domain(domain)? = try read() else { return XCTFail("Missing domain trust") }
        let view = try NativeChatDomainFactView(domain: domain, locale: Locale(identifier: "fr")).inspect()
        _ = try view.find(text: "-4,5")
        let long = String(repeating: "a", count: 63)
        for host in [
            "",
            "a..b",
            "-a",
            "a-",
            "é",
            "test/b",
            long + "b",
            Array(repeating: long, count: 4).joined(separator: ".")
        ] {
            XCTAssertNil(try read(host), host)
        }
        XCTAssertNil(try read(id: "invalid"))
        XCTAssertNil(try read(up: -1))
        XCTAssertNil(try read(down: 0.5))
        XCTAssertNil(try read(up: 2_147_483_648))
        XCTAssertNil(try read(score: "5"))
    }

    func testMalformedReferenceDataNeverRendersAPartialList() throws {
        for (option, first, second, wrongLength, wrongCase, heading, codes) in [
            ("countries", "CA", "JP", "JPN", "jp", "Countries", "CA, JP"),
            ("currencies", "cad", "usd", "us", "USD", "Currencies", "CAD, USD")
        ] {
            func read(_ values: [String]) throws -> NativeChatMCPFact? {
                try NativeChatMCPFact.make(
                    tool: "read_reference_data", option: .string(option),
                    content: value(["success": true, "results": values.map { ["code": $0] }])
                )
            }

            let visible = try renderedTexts(XCTUnwrap(read([first, second])))
            XCTAssertTrue(visible.contains(heading), option)
            XCTAssertTrue(visible.contains(codes), option)
            XCTAssertNil(try read([]), option)
            XCTAssertNil(try read([first, wrongLength]), option)
            XCTAssertNil(try read([first, wrongCase]), option)
        }
    }
}
