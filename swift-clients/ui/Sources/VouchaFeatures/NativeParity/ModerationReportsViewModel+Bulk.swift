import VouchaAPI
import VouchaLocalization
import VouchaModels

public extension ModerationReportsViewModel {
    func bulkDismissSelected() async {
        guard viewerTier.isStaff, let client, beginQueueMutation() else { return }
        defer { isMutatingQueue = false }
        let selected = allLoadedStaffReports().filter { selectedReportIds.contains($0.id) }
        let eligible = selected.filter { actionIsAllowed(.dismiss, for: $0) }
        let skipped = Set(selected.map(\.id)).subtracting(eligible.map(\.id))
        skipped.forEach { actionErrors[$0] = .message(.nativeSwiftModerationReportsSkippedResolved) }
        await resolveAllSettled(eligible, as: .dismissed, client: client)
        if mode == .grouped {
            await refreshGroupedAfterActions()
        }
    }

    func bulkRemoveSelected() async {
        guard viewerTier.canRemove, let client, beginQueueMutation() else { return }
        defer { isMutatingQueue = false }
        failedDeletionTargets.removeAll()
        let loadedReports = allLoadedStaffReports()
        let selected = loadedReports.filter { selectedReportIds.contains($0.id) }
        let grouped = Dictionary(grouping: selected.filter { actionIsAllowed(.removeTarget, for: $0) }) {
            "\($0.entityType):\($0.entityId)"
        }
        let eligibleIds = Set(grouped.values.flatMap { $0 }.map(\.id))
        for item in Set(selected.map(\.id)).subtracting(eligibleIds) {
            actionErrors[item] = .message(.nativeSwiftModerationReportsOrdinaryReportsOnly)
        }
        var removed = 0
        var deleted = 0
        var conflicted = false
        for reports in grouped.values {
            guard let representative = reports.first else { continue }
            let ids = Set(reports.map(\.id))
            inFlightReportIds.formUnion(ids)
            do {
                let response: PostDeletionResponse = try await client.send(.deletePost(
                    postId: representative.entityId,
                    expectedRemoved: reports.allSatisfy { $0.removedFromCommunity == true }
                ))
                switch response.outcome {
                case .deleted: deleted += 1
                case .removedFromCommunity: removed += 1
                }
                let allTargetIds = Set(loadedReports.filter {
                    $0.entityType == representative.entityType && $0.entityId == representative.entityId
                }.map(\.id))
                evict(allTargetIds)
            } catch {
                if isDeletionConflict(error) {
                    selectedReportIds.subtract(ids)
                    conflicted = true
                }
                reports.forEach { failedDeletionTargets[$0.id] = $0.entityId }
                ids.forEach { actionErrors[$0] = message(for: error) }
            }
            inFlightReportIds.subtract(ids)
        }
        if mode == .grouped {
            await refreshGroupedAfterActions()
        } else if removed > 0 || conflicted {
            await load()
        }
        showDeletionSummary(removed: removed, deleted: deleted)
    }

    private func showDeletionSummary(removed: Int, deleted: Int) {
        if removed + deleted > 0 {
            let summary = UiVerbatimText.message(.sharedPostDeletionSummary, parameters: [
                "deleted": String(deleted), "removed": String(removed)
            ])
            notice = removed > 0 ? .joined([summary, .message(.sharedPostDeletionAppeal)]) : summary
        }
    }

    func dismissLoadedReports(in clusterId: String) async {
        guard viewerTier.isStaff, let client,
              let cluster = clusters.first(where: { $0.id == clusterId }),
              beginQueueMutation()
        else { return }
        defer { isMutatingQueue = false }
        let loaded = activeReports(in: cluster)
        let eligible = loaded.filter { actionIsAllowed(.dismiss, for: $0) }
        let skipped = Set(loaded.map(\.id)).subtracting(eligible.map(\.id))
        skipped.forEach { actionErrors[$0] = .message(.nativeSwiftModerationReportsDedicatedDecision) }
        await resolveAllSettled(eligible, as: .dismissed, client: client)
        await refreshGroupedAfterActions()
    }

    private func resolveAllSettled(
        _ reports: [StaffModerationReport],
        as status: ModerationReportResolution,
        client: APIClient
    ) async {
        for report in reports {
            guard !inFlightReportIds.contains(report.id) else { continue }
            inFlightReportIds.insert(report.id)
            actionErrors[report.id] = nil
            do {
                try await resolve(report, as: status, client: client)
            } catch {
                actionErrors[report.id] = message(for: error)
            }
            inFlightReportIds.remove(report.id)
        }
    }
}
