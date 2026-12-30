import Observation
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

    struct Detail: Decodable, Identifiable {
        let id: String
        let topicName: String
        let claimedRole: String
        let state: String
        let rejectionReason: String?
        let revocationReason: String?

        var status: UiMessageKey? {
            switch state {
            case "verified": .notificationsKindTopicClaimVerifiedTitle
            case "rejected": .notificationsKindTopicClaimRejectedTitle
            case "revoked": .notificationsKindTopicClaimRevokedTitle
            case "pending": .nativeTaxonomyModerationPending
            default: nil
            }
        }

        var reason: String? {
            switch state {
            case "rejected": rejectionReason
            case "revoked": revocationReason
            default: nil
            }
        }
    }

    func fetch(client: APIClient, after: String?) async throws -> Page<Detail> {
        let page: Page<Detail> = try await client.claimDecisionPage(topicId: topicId, after: after)
        // The server follows topic merges, while the notification retains the original topic ID.
        return Page(results: page.results.filter { $0.id == id }, pageInfo: page.pageInfo)
    }
}

struct ClaimDecisionView: View {
    @Environment(\.locale)
    private var locale
    @Environment(\.dismiss)
    private var dismiss
    let target: ClaimDecision
    let client: APIClient
    @Observable
    final class Loading {
        var pages = CursorPaginationState<ClaimDecision.Detail>()
        var requestId = UUID()
        var retryAt: Date?
    }

    @State
    var loading = Loading()

    private func message(for failure: VouchaError) -> UiMessageKey {
        if failure.isStaffMfaRequired { return .sharedStaffMfaBannerTitle }
        switch failure {
        case .unauthorized, .sessionExpired, .api(401, _), .apiMessage(401, _, _):
            return .nativeAuthSignInToContinue
        case .forbidden, .api(403, _), .apiMessage(403, _, _):
            return .nativeSwiftRouteSurfaceRestricted
        case .api(429, _), .apiMessage(429, _, _):
            return .sharedRateLimitRetryLater
        case .notFound, .network, .api, .apiMessage:
            return .nativeAuthoredPostUnavailable
        default:
            return .nativeCommonSomethingWentWrong
        }
    }

    var body: some View {
        NavigationStack {
            List {
                Text(UiMessages.string(loading.pages.items.first?.status ?? target.title, locale: locale))
                    .font(.headline)
                if let claim = loading.pages.items.first {
                    ClaimDecisionDetailView(claim: claim)
                } else if loading.pages.isLoading {
                    ProgressView()
                } else if loading.pages.lastError != nil || loading.pages.hasMore {
                    if let failure = loading.pages.lastError {
                        Text(UiMessages.string(message(for: failure), locale: locale))
                        if let retryAt = loading.retryAt {
                            Text(UiMessages.date(retryAt, time: .standard, locale: locale, timeZone: .current))
                        }
                    }
                    Button(UiMessages.string(
                        loading.pages.lastError == nil ? .nativeSwiftCommonLoadMore : .nativeCommonRetry, locale: locale
                    )) { loading.requestId = UUID() }
                } else {
                    Text(UiMessages.string(.nativeSwiftRouteSurfaceNoResults, locale: locale))
                }
            }
            .toolbar {
                Button(UiMessages.string(.nativeSwiftCommonDone, locale: locale)) { dismiss() }
            }
        }
        .task(id: loading.requestId) {
            guard let request = loading.pages.beginNextPage() else { return }
            loading.retryAt = nil
            do {
                let page = try await target.fetch(client: client, after: request.cursor)
                try Task.checkCancellation()
                let matches = page.results
                let next = page.pageInfo.endCursor
                loading.pages.complete(
                    request, items: matches, endCursor: next,
                    hasNextPage: matches.isEmpty && page.pageInfo.hasNextPage &&
                        next?.isEmpty == false && next != request.cursor
                )
            } catch {
                if Task.isCancelled {
                    loading.pages.cancel(request)
                } else if let limit = error as? ClaimDecisionRateLimit {
                    loading.retryAt = limit.retryAt
                    loading.pages.fail(request, error: .api(statusCode: 429, preconditionCode: nil))
                } else {
                    let failure = error as? VouchaError ?? .api(statusCode: 0, preconditionCode: nil)
                    loading.pages.fail(request, error: failure)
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
