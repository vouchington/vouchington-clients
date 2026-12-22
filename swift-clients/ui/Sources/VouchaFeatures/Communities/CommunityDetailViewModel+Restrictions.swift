import VouchaModels

extension CommunityDetailViewModel {
    /// Only active restrictions can be lifted.
    var canLiftRestrictions: Bool {
        selectedTab != .restrictions || restrictionStatus == .active
    }

    var showsNoPastRestrictions: Bool {
        selectedTab == .restrictions && restrictionStatus == .past && state == .loaded
            && rowPagination.hasLoadedPage && !rowPagination.hasMore && summary.rows.isEmpty
    }

    /// Switching lists drops the rows and cursor; `load()` makes earlier responses stale.
    func selectRestrictionStatus(_ status: CommunityRestrictionStatus) async {
        guard status != restrictionStatus else { return }
        restrictionStatus = status
        summary.rows = []
        await load()
    }
}
