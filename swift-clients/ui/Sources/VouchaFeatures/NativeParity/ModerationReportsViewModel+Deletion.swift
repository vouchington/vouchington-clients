import VouchaAPI
import VouchaCore
import VouchaLocalization
import VouchaModels

extension ModerationReportsViewModel {
    var missingDeletionFailures: [(id: String, message: UiVerbatimText)] {
        guard mode == .flat else { return [] }
        let visible = Set(staffReports.map(\.id))
        return failedDeletionTargets.keys.sorted().compactMap { id in
            guard !visible.contains(id), let target = failedDeletionTargets[id], let error = actionErrors[id] else {
                return nil
            }
            return (id, .joined([.protocolValue(target), error]))
        }
    }

    func isDeletionConflict(_ error: Error) -> Bool {
        (error as? VouchaError)?.apiStatusCode == 409
    }

    func evictDeletedTarget(_ report: StaffModerationReport) {
        let loaded = allLoadedStaffReports().filter {
            $0.entityType == report.entityType && $0.entityId == report.entityId
        }
        let failed = failedDeletionTargets.filter { $0.value == report.entityId }
        evict(Set(loaded.map(\.id)).union(failed.keys))
    }

    func deleteTarget(_ report: StaffModerationReport, client: APIClient) async throws {
        let response: PostDeletionResponse
        do {
            response = try await client.send(.deletePost(
                postId: report.entityId, expectedRemoved: report.removedFromCommunity == true
            ))
        } catch {
            if isDeletionConflict(error) {
                failedDeletionTargets[report.id] = report.entityId
                selectedReportIds.remove(report.id)
                if mode == .grouped {
                    await refreshGroupedAfterActions()
                } else {
                    await load()
                }
            }
            throw error
        }
        evictDeletedTarget(report)
        if response.outcome == .removedFromCommunity {
            if mode == .flat { await load() }
            notice = .message(.sharedPostDeletionRemoved)
        } else {
            notice = .message(.sharedPostDeletionDeleted)
        }
    }
}
