import Observation
import VouchaAPI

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
    private var opened = false
    private(set) var isRead: Bool
    private(set) var isSaving = false
    private(set) var failed = false
    private(set) var canEdit = false

    init(client: APIClient, viewerId: String, itemId: String, isRead: Bool) {
        self.client = client
        epoch = client.sessionEpoch
        self.viewerId = viewerId
        self.itemId = itemId
        self.isRead = isRead
    }

    func open() async {
        guard !opened, client.sessionEpoch == epoch else { return }
        opened = true
        // The route knows the viewer ID but not whether the account is suspended.
        guard let response: NativeIdentityResponse = try? await client.send(.myIdentity, expectedSessionEpoch: epoch),
              response.identity.id == viewerId, response.identity.suspendedAt == nil,
              client.sessionEpoch == epoch, !Task.isCancelled else { return }
        canEdit = true
        if !isRead { await save(read: true) }
    }

    func markUnread() async {
        guard canEdit, isRead else { return }
        await save(read: false)
    }

    private func save(read: Bool) async {
        guard !isSaving, client.sessionEpoch == epoch, !Task.isCancelled else { return }
        isSaving = true
        failed = false
        defer { isSaving = false }
        let endpoint = read
            ? Endpoint.markRssFeedItemRead(rssFeedItemId: itemId)
            : Endpoint.markRssFeedItemUnread(rssFeedItemId: itemId)
        do {
            let _: EmptyResponse = try await client.send(endpoint, expectedSessionEpoch: epoch)
            guard client.sessionEpoch == epoch else { return }
            isRead = read
        } catch {
            failed = client.sessionEpoch == epoch && !Task.isCancelled
        }
    }
}
