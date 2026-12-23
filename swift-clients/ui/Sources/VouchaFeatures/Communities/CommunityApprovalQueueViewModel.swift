import Foundation
import Observation
import VouchaAPI
import VouchaCore
import VouchaLocalization
import VouchaModels

/// Posts waiting for approval, including the ones automod holds.
@Observable
@MainActor
final class CommunityApprovalQueueViewModel {
    var pagination = CursorPaginationState<CommunityModerationQueueEntry>()
    var canModerate: Bool
    var replaceNextPage = true
    /// Keyed by post ID. A post has a draft while its rejection reason is being written.
    var rejectionDrafts: [String: String] = [:]
    var reviewingPostIds: Set<String> = []
    var reviewErrors: [String: UiMessage] = [:]
    /// Says why a review was refused when its post is no longer in the list.
    var reviewNotice: CommunityApprovalReviewNotice?
    /// Keyed by post ID.
    var destinations: [String: CommunityApprovalDestination] = [:]
    /// Changes when access is lost, so a review that answers afterwards is ignored.
    var reviewGeneration = 0
    let client: APIClient?
    let slug: String
    /// Platform staff override a publication, which the server only accepts with a reason code.
    let isStaff: Bool

    init(client: APIClient?, slug: String, canModerate: Bool, isStaff: Bool = false) {
        self.client = client
        self.slug = slug
        self.canModerate = canModerate
        self.isStaff = isStaff
    }

    func loadNextPage() async {
        guard canModerate, let client, let request = pagination.beginNextPage() else { return }
        let replacing = replaceNextPage
        do {
            let response: CommunityModerationQueueResponse = try await client.send(
                .communityModerationQueue(idOrSlug: slug, after: request.cursor, limit: 20, source: .communityReview)
            )
            guard pagination.isCurrent(request), !Task.isCancelled else {
                pagination.cancel(request)
                return
            }
            guard response.viewerTier == .moderator else {
                denyAccess()
                return
            }
            let entries = response.entries
                .filter { $0.queueSource == CommunityModerationQueueSource.communityReview.rawValue }
            let found = try await loadDestinations(client: client, for: entries)
            guard pagination.isCurrent(request), !Task.isCancelled else {
                pagination.cancel(request)
                return
            }
            if replacing {
                pagination.replaceItems([])
                destinations = [:]
            }
            destinations.merge(found) { _, new in new }
            pagination.complete(
                request,
                items: entries,
                endCursor: response.pageInfo.endCursor,
                hasNextPage: response.pageInfo.hasNextPage
            )
            replaceNextPage = false
        } catch {
            guard pagination.isCurrent(request) else { return }
            if Task.isCancelled {
                pagination.cancel(request)
            } else if isAuthorizationFailure(error) {
                denyAccess()
            } else {
                pagination.fail(request, error: (error as? VouchaError) ?? .unexpected(error.localizedDescription))
            }
        }
    }

    func refresh() async {
        let preserved = pagination.items
        pagination.reset()
        pagination.replaceItems(preserved)
        replaceNextPage = true
        await loadNextPage()
    }

    func denyAccess() {
        canModerate = false
        pagination.reset()
        reviewGeneration += 1
        reviewingPostIds = []
        rejectionDrafts = [:]
        reviewErrors = [:]
        reviewNotice = nil
        destinations = [:]
    }

    private func isAuthorizationFailure(_ error: Error) -> Bool {
        guard let error = error as? VouchaError else { return false }
        switch error {
        case .unauthorized, .sessionExpired, .forbidden: return true
        case .api(statusCode: 401, _), .api(statusCode: 403, _),
             .apiMessage(statusCode: 401, _, _), .apiMessage(statusCode: 403, _, _): return true
        default: return false
        }
    }
}
