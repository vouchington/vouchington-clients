import Observation
import VouchaAPI
import VouchaAuth
import VouchaCore
import VouchaLocalization
import VouchaModels

/// The series one account follows or subscribes to.
@Observable
@MainActor
final class ExperienceSeriesRelationshipsModel {
    private(set) var pagination = CursorPaginationState<ExperienceSeriesRelationship>()
    private(set) var isRemoving = false
    private(set) var errorMessage: UiVerbatimText?
    private let client: APIClient

    init(client: APIClient) {
        self.client = client
    }

    var rows: [ExperienceSeriesRelationship] {
        pagination.items.filter(\.isActive)
    }

    func loadNextPage() async {
        guard let request = pagination.beginNextPage() else { return }
        do {
            let page: Page<ExperienceSeriesRelationship> = try await client.send(
                .experienceSeriesRelationships(after: request.cursor)
            )
            pagination.complete(
                request, items: page.results,
                endCursor: page.pageInfo.endCursor, hasNextPage: page.pageInfo.hasNextPage
            )
        } catch {
            if Task.isCancelled {
                pagination.cancel(request)
            } else {
                pagination.fail(request, error: error as? VouchaError ?? .api(statusCode: 0, preconditionCode: nil))
            }
        }
    }

    /// Drops one relationship from its row once the server confirms. Removing twice is harmless.
    func remove(id: String, predicate: String) async {
        guard !isRemoving else { return }
        isRemoving = true
        errorMessage = nil
        do {
            let _: EmptyResponse = try await client.send(
                .removeExperienceSeriesRelationship(id: id, predicate: predicate)
            )
            pagination.replaceItems(pagination.items.map { row in
                guard row.id == id else { return row }
                var updated = row
                if predicate == "follow" {
                    updated.followedAt = nil
                } else {
                    updated.subscribedAt = nil
                }
                return updated
            })
        } catch {
            errorMessage = .message(.nativeCommonSomethingWentWrong)
        }
        isRemoving = false
    }
}
