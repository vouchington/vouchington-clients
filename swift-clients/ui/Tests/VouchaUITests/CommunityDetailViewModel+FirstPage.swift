import VouchaAPI
@testable import VouchaFeatures

extension CommunityDetailViewModel {
    func loadRows(client: APIClient) async throws -> [NativeRouteDestinationRow] {
        try await loadRows(
            client: client,
            after: nil,
            tab: selectedTab,
            revision: communityLoadRevision
        ).items.map(\.row)
    }
}
