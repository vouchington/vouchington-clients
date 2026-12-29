import SwiftUI
import VouchaAPI
import VouchaCore
import VouchaLocalization
import VouchaModels

struct ClaimDecision: Identifiable {
    let id: String
    let topicId: String
    let title: UiMessageKey

    init?(_ notification: VouchaNotification, path: String) {
        guard notification.entityType == .topicClaim,
              path.hasPrefix("/topic-claims/"),
              let event = notification.eventKey else { return nil }
        let topic = String(path.dropFirst("/topic-claims/".count))
        let prefix = notification.kind.rawValue + ":"
        guard UUID(uuidString: topic) != nil, event.hasPrefix(prefix),
              UUID(uuidString: String(event.dropFirst(prefix.count))) != nil else { return nil }
        switch notification.kind {
        case .topicClaimVerified: title = .notificationsKindTopicClaimVerifiedTitle
        case .topicClaimRejected: title = .notificationsKindTopicClaimRejectedTitle
        case .topicClaimRevoked: title = .notificationsKindTopicClaimRevokedTitle
        default: return nil
        }
        topicId = topic
        id = String(event.dropFirst(prefix.count))
    }

    struct Detail: Decodable, Sendable, Identifiable {
        let id: String
        let topicId: String
        let topicName: String
        let claimedRole: String
        let state: String
        let rejectionReason: String?
        let revocationReason: String?

        var reason: String? {
            switch state {
            case "rejected": rejectionReason
            case "revoked": revocationReason
            default: nil
            }
        }
    }

    func fetch(client: APIClient, after: String?) async throws -> Page<Detail> {
        let page: Page<Detail> = try await client.send(.topicClaims(idOrSlug: topicId, mineOnly: true, after: after))
        return Page(results: page.results.filter { $0.id == id && $0.topicId == topicId }, pageInfo: page.pageInfo)
    }
}

struct ClaimDecisionView: View {
    @Environment(\.locale)
    private var locale
    @Environment(\.dismiss)
    private var dismiss
    let target: ClaimDecision
    let client: APIClient
    @State
    private var pages = CursorPaginationState<ClaimDecision.Detail>()
    @State
    private var requestId = UUID()

    var body: some View {
        NavigationStack {
            List {
                Text(UiMessages.string(target.title, locale: locale)).font(.headline)
                if let claim = pages.items.first {
                    ClaimDecisionDetailView(claim: claim)
                } else if pages.isLoading {
                    ProgressView()
                } else if pages.lastError != nil || pages.hasMore {
                    Button(UiMessages.string(
                        pages.lastError == nil ? .nativeSwiftCommonLoadMore : .nativeCommonRetry, locale: locale
                    )) { requestId = UUID() }
                } else {
                    Text(UiMessages.string(.nativeSwiftRouteSurfaceNoResults, locale: locale))
                }
            }
            .toolbar {
                Button(UiMessages.string(.nativeSwiftCommonDone, locale: locale)) { dismiss() }
            }
        }
        .task(id: requestId) {
            guard let request = pages.beginNextPage() else { return }
            do {
                let page = try await target.fetch(client: client, after: request.cursor)
                try Task.checkCancellation()
                let matches = page.results
                let next = page.pageInfo.endCursor
                pages.complete(
                    request, items: matches, endCursor: next,
                    hasNextPage: matches.isEmpty && page.pageInfo.hasNextPage &&
                        next?.isEmpty == false && next != request.cursor
                )
            } catch {
                if Task.isCancelled {
                    pages.cancel(request)
                } else {
                    pages.fail(request, error: error as? VouchaError ?? .api(statusCode: 0, preconditionCode: nil))
                }
            }
        }
    }
}

struct ClaimDecisionDetailView: View {
    let claim: ClaimDecision.Detail

    var body: some View {
        Text(verbatim: claim.topicName)
        Text(verbatim: claim.claimedRole)
        if let reason = claim.reason { Text(verbatim: reason) }
    }
}
