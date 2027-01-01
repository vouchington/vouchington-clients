import Foundation

extension CannedFeedURLProtocol {
    struct CapturedRequest {
        let sequence: UInt64
        let url: URL
        let method: String
        let body: String?
        let ifNoneMatch: String?
        let idempotencyKey: String?
        let expectedViewer: String?
    }
}
