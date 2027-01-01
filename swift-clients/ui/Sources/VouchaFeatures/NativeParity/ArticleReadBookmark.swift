import Foundation
import Observation
import VouchaAPI
import VouchaCore
import VouchaLocalization

/// One successful article open. A refresh of the view must not undo an explicit Mark unread.
@MainActor
@Observable
final class ArticleReadBookmark {
    let viewerId: String
    private let client: APIClient
    private let epoch: UInt64
    private let itemId: String
    @ObservationIgnored
    var unreadTask: Task<Void, Never>?
    @ObservationIgnored
    private var marking: Task<Void, Never>?
    private var openCompleted = false
    private(set) var isRead: Bool
    private(set) var isSaving = false
    private(set) var failure: UiMessageKey?
    private(set) var retryAt: Date?
    private(set) var canEdit = false

    init(client: APIClient, viewerId: String, itemId: String, isRead: Bool) {
        self.client = client
        epoch = client.sessionEpoch
        self.viewerId = viewerId
        self.itemId = itemId
        self.isRead = isRead
    }

    func open() async {
        // A returning view can arrive before its cancelled predecessor leaves the transport.
        await marking?.value
        guard !openCompleted, client.sessionEpoch == epoch, !Task.isCancelled else { return }
        // The route knows the viewer ID but not whether the account is suspended.
        guard let response: NativeIdentityResponse = try? await client.send(.myIdentity, expectedSessionEpoch: epoch),
              response.identity.id == viewerId, response.identity.suspendedAt == nil,
              client.sessionEpoch == epoch, !Task.isCancelled, !openCompleted, marking == nil else { return }
        canEdit = true
        if isRead {
            openCompleted = true
            return
        }
        let request = Task {
            await save(read: true)
            openCompleted = isRead
            marking = nil
        }
        marking = request
        await withTaskCancellationHandler {
            await request.value
        } onCancel: {
            request.cancel()
        }
    }

    func markUnread() async {
        guard canEdit, isRead else { return }
        await save(read: false)
    }

    private func save(read: Bool) async {
        guard !isSaving, client.sessionEpoch == epoch, !Task.isCancelled else { return }
        isSaving = true
        failure = nil
        retryAt = nil
        defer { isSaving = false }
        let endpoint = read
            ? Endpoint.markRssFeedItemRead(rssFeedItemId: itemId)
            : Endpoint.markRssFeedItemUnread(rssFeedItemId: itemId)
        do {
            let _: EmptyResponse = try await client.send(endpoint, expectedSessionEpoch: epoch)
            guard client.sessionEpoch == epoch else { return }
            isRead = read
        } catch {
            guard client.sessionEpoch == epoch, !Task.isCancelled else { return }
            if let limit = error as? ArticleReadRateLimit {
                failure = .sharedRateLimitRetryLater
                retryAt = limit.retryAt
            } else if let api = error as? VouchaError, api.apiStatusCode == 403, api.isStaffMfaRequired {
                failure = .sharedStaffMfaBannerBody
            } else {
                failure = .extractedMyFediverseFollowingSaveFailed
            }
        }
    }
}
