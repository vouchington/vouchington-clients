import VouchaAPI
import VouchaCore
import VouchaLocalization
import VouchaModels

extension ModerationReportsViewModel {
    func isDeletionConflict(_ error: Error) -> Bool {
        (error as? VouchaError)?.apiStatusCode == 409
    }

    func deleteTarget(_ report: StaffModerationReport, client: APIClient) async throws {
        let response: PostDeletionResponse
        do {
            response = try await client.send(.deletePost(
                postId: report.entityId, expectedRemoved: report.removedFromCommunity == true
            ))
        } catch {
            if isDeletionConflict(error) {
                selectedReportIds.remove(report.id)
                if mode == .grouped {
                    await refreshGroupedAfterActions()
                } else {
                    await load()
                }
            }
            throw error
        }
        let targetIds = Set(allLoadedStaffReports().filter {
            $0.entityType == report.entityType && $0.entityId == report.entityId
        }.map(\.id))
        evict(targetIds)
        if response.outcome == .removedFromCommunity {
            if mode == .flat { await load() }
            notice = .message(.sharedPostDeletionRemoved)
        } else {
            notice = .message(.sharedPostDeletionDeleted)
        }
    }
}
