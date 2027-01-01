import VouchaAPI
import VouchaCore
import VouchaModels

struct ListFollowSession {
    let client: APIClient
    let viewerId: String
    let epoch: UInt64

    init(client: APIClient, viewerId: String) {
        self.client = client
        self.viewerId = viewerId
        epoch = client.sessionEpoch
    }

    var isCurrent: Bool {
        client.sessionEpoch == epoch
    }

    func verify() async throws -> Bool {
        guard isCurrent, !viewerId.isEmpty else { throw VouchaError.sessionExpired }
        let response: NativeIdentityResponse = try await client.send(.myIdentity, expectedSessionEpoch: epoch)
        guard isCurrent, response.identity.id == viewerId else { throw VouchaError.sessionExpired }
        try Task.checkCancellation()
        return response.identity.suspendedAt == nil
    }

    func setFollowing(_ following: Bool, id: String) async throws {
        guard try await verify() else { throw VouchaError.forbidden(preconditionCode: nil) }
        let endpoint: Endpoint = following
            ? .bookmark(entityType: "list", entityId: id, predicate: "follow")
            : .unbookmark(entityType: "list", entityId: id, predicate: "follow")
        let _: EmptyResponse = try await client.send(endpoint, expectedSessionEpoch: epoch)
        guard isCurrent else { throw VouchaError.sessionExpired }
    }
}
