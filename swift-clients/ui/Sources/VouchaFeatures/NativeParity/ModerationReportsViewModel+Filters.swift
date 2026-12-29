import VouchaModels

public extension ModerationReportsViewModel {
    func updateStatus(_ value: ModerationReportStatus) async {
        guard !isQueueActionInProgress, value != status else { return }
        status = value
        await resetAndReload()
    }

    func updateMode(_ value: ModerationReportsMode) async {
        guard !isQueueActionInProgress else { return }
        let allowedValue = viewerTier.isStaff ? value : .flat
        guard allowedValue != mode else { return }
        mode = allowedValue
        aboutCommunityModerator = false
        await resetAndReload()
    }

    func toggleModeratorFilter() async {
        guard viewerTier.isStaff, mode == .grouped, !isLoading, !isQueueActionInProgress else { return }
        aboutCommunityModerator.toggle()
        clusters = []
        duplicateClusters = []
        await resetAndReload()
    }

    func updateSort(_ value: ModerationReportSort) async {
        guard !isQueueActionInProgress else { return }
        let allowedValue = viewerTier.isStaff ? value : .createdAtDesc
        guard allowedValue != sort else { return }
        sort = allowedValue
        await resetAndReload()
    }
}
