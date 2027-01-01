import Foundation
@testable import VouchaAPI
import XCTest

final class FollowerDistributionEndpointTests: XCTestCase {
    func testShareEndpointsHaveNoRequestBody() {
        assertEndpoint(
            .sharePostWithFollowers(postId: "post / id"),
            method: .POST,
            path: "/api/v1/posts/post%20%2F%20id/shares"
        )
        assertEndpoint(
            .shareRssFeedItemWithFollowers(rssFeedItemId: "item / id"),
            method: .POST,
            path: "/api/v1/rss-feed-items/item%20%2F%20id/shares"
        )
    }

    func testDistributionNotesAndWithdrawal() throws {
        assertEndpoint(
            .sharePostWithFollowers(postId: "post", note: "Message"),
            method: .POST,
            path: "/api/v1/posts/post/shares",
            body: ["note": "Message"]
        )
        assertEndpoint(
            .shareRssFeedItemWithFollowers(rssFeedItemId: "rss", note: "Message"),
            method: .POST,
            path: "/api/v1/rss-feed-items/rss/shares",
            body: ["note": "Message"]
        )
        assertEndpoint(
            .sendPostToFollowers(postId: "post", request: .allFollowers(note: "Message")),
            method: .POST,
            path: "/api/v1/posts/post/sends",
            body: ["audience": "all_followers", "note": "Message"]
        )
        let recipient = "01900000-0000-7000-8000-000000000001"
        let request = try FollowerDistributionRequest(selectedRecipientIds: [recipient], note: "Message")
        assertEndpoint(
            .sendRssFeedItemToFollowers(rssFeedItemId: "rss", request: request),
            method: .POST,
            path: "/api/v1/rss-feed-items/rss/sends",
            body: ["audience": "selected_followers", "note": "Message", "recipient_user_ids": [recipient]]
        )
        assertEndpoint(.deleteShare(distributionId: "a/b"), method: .DELETE, path: "/api/v1/shares/a%2Fb")
    }

    func testSendEndpointsEncodeSelectedRecipientIds() throws {
        let request = try FollowerDistributionRequest(selectedRecipientIds: [
            "01900000-0000-7000-8000-000000000001",
            "01900000-0000-7000-8000-000000000002"
        ])
        let post = Endpoint.sendPostToFollowers(postId: "post-1", request: request)
        let rss = Endpoint.sendRssFeedItemToFollowers(rssFeedItemId: "item-1", request: request)

        assertEndpoint(
            post,
            method: .POST,
            path: "/api/v1/posts/post-1/sends",
            body: [
                "audience": "selected_followers",
                "recipient_user_ids": ["01900000-0000-7000-8000-000000000001", "01900000-0000-7000-8000-000000000002"]
            ]
        )
        assertEndpoint(
            rss,
            method: .POST,
            path: "/api/v1/rss-feed-items/item-1/sends",
            body: [
                "audience": "selected_followers",
                "recipient_user_ids": ["01900000-0000-7000-8000-000000000001", "01900000-0000-7000-8000-000000000002"]
            ]
        )
    }

    func testSelectedRecipientsRejectEmptyDuplicatesAndInvalidIdsButNotCount() throws {
        XCTAssertThrowsError(try FollowerDistributionRequest(selectedRecipientIds: [])) {
            XCTAssertEqual($0 as? FollowerDistributionRequestError, .emptySelectedRecipients)
        }
        let recipientId = "01900000-0000-7000-8000-000000000001"
        XCTAssertThrowsError(try FollowerDistributionRequest(selectedRecipientIds: [recipientId, recipientId])) {
            XCTAssertEqual($0 as? FollowerDistributionRequestError, .duplicateSelectedRecipients)
        }
        // The recipient cap is server-configured, so the request itself does not cap the count.
        XCTAssertNoThrow(try FollowerDistributionRequest(selectedRecipientIds: (0 ... 100).map {
            String(format: "01900000-0000-7000-8000-%012d", $0)
        }))
        XCTAssertThrowsError(try FollowerDistributionRequest(selectedRecipientIds: ["not-a-uuid"])) {
            XCTAssertEqual($0 as? FollowerDistributionRequestError, .invalidRecipientId)
        }
    }

    func testFollowerSearchIncludesQueryAndCursor() {
        let endpoint = Endpoint.userFollowers(userId: "owner / id", query: "alex", after: "cursor", limit: 25)

        XCTAssertEqual(endpoint.path, "/api/v1/users/owner%20%2F%20id/users/followers")
        XCTAssertEqual(endpoint.queryItems, [
            .init(name: "limit", value: "25"),
            .init(name: "q", value: "alex"),
            .init(name: "after", value: "cursor")
        ])
    }

    func testAcceptedResponseDecodesDistributionId() throws {
        let response = try makeVouchaDecoder().decode(
            FollowerDistributionAcceptedResponse.self,
            from: Data(#"{"status":"accepted","distribution_id":"distribution-1"}"#.utf8)
        )

        XCTAssertEqual(response, .init(status: "accepted", distributionId: "distribution-1"))
    }
}
