@testable import VouchaAPI
import XCTest

final class PostImagesEndpointTests: XCTestCase {
    func testReplacementIncludesOriginalPlacements() {
        assertEndpoint(
            Endpoint.setPostImages(
                postId: "post 1",
                images: [.init(imageId: "image-1", orderIndex: 1)],
                expectedImages: [.init(imageId: "original", orderIndex: 0)]
            ),
            method: .PUT,
            path: "/api/v1/posts/post%201/images",
            body: [
                "images": [["image_id": "image-1", "order_index": 1]],
                "expected_images": [["image_id": "original", "order_index": 0]]
            ]
        )
    }
}
