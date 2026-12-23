import Foundation
import VouchaAPI
import VouchaModels

/// Where a waiting link post points, and the version of the post that pointed there.
struct CommunityApprovalDestination: Equatable {
    let reviewVersion: String?
    let text: String
    /// `nil` when the address is not one the app opens. It is still shown.
    let url: URL?
}

extension CommunityApprovalQueueViewModel {
    /// The destination of the version in this row. One read for another version is not shown.
    func destination(for entry: CommunityModerationQueueEntry) -> CommunityApprovalDestination? {
        guard let postId = entry.reviewablePostId, let destination = destinations[postId],
              destination.reviewVersion == entry.reviewVersion else { return nil }
        return destination
    }

    /// The queue has no link, so it is read from the pending posts until every row is found.
    func loadDestinations(
        client: APIClient,
        for entries: [CommunityModerationQueueEntry]
    ) async throws -> [String: CommunityApprovalDestination] {
        var missing = Set(entries.compactMap(\.reviewablePostId))
        var found: [String: CommunityApprovalDestination] = [:]
        var after: String?
        while !missing.isEmpty {
            let page: CommunityPendingPostDestinationsResponse = try await client.send(
                .communityPendingPosts(idOrSlug: slug, after: after, limit: 100)
            )
            for postId in missing.intersection(page.posts.keys) {
                missing.remove(postId)
                guard let embed = page.postLinkEmbeds?[postId], let text = embed.sourceUrl?.trimmedOrNil
                else { continue }
                found[postId] = CommunityApprovalDestination(
                    reviewVersion: page.posts[postId]?.reviewVersion,
                    text: text,
                    url: embed.validatedSourceURL
                )
            }
            guard page.pageInfo.hasNextPage, let endCursor = page.pageInfo.endCursor else { break }
            after = endCursor
        }
        return found
    }
}
