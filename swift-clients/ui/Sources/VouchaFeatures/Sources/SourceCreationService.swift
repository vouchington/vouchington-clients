import Foundation
import VouchaAPI
import VouchaModels

struct SourceCreationService {
    var create: @Sendable (String) async throws -> RssFeedImportSubmission
    var status: @Sendable (String) async throws -> RssFeedImportStatus
    var topic: @Sendable (String) async throws -> String?

    static func live(client: APIClient) -> Self {
        Self(
            create: { try await client.send(.createSource(rssFeedURL: $0, follow: true)) },
            status: { try await client.send(.rssFeedImportStatus(importId: $0)) },
            topic: { id in
                let detail: RssFeedDetailResponse = try await client.send(.rssFeed(id: id))
                return detail.rssFeed.id == id ? detail.rssFeed.topicId : nil
            }
        )
    }

    static func validStatusURL(_ value: String, importId: String, baseURL: URL) -> Bool {
        APIClient.validRssFeedImportStatusURL(value, importId: importId, baseURL: baseURL)
    }
}
