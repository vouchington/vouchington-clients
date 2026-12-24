public extension PostsListViewModel {
    /// The selected post feed. `nil` for the site-wide list, which has no switcher.
    var scope: PostFeedScope? {
        PostFeedScope(rawValue: feedType)
    }

    /// Switch feeds. Rows, cursor and errors of the earlier feed are dropped before the first
    /// request of the new one, and a late response for the earlier feed is ignored.
    func select(_ scope: PostFeedScope) async {
        guard self.scope != nil, self.scope != scope else { return }
        feedType = scope.rawValue
        await reload()
    }

    /// Load the first page for one account. Another account's list is dropped first.
    func reload(accountId: String?) async {
        loadedAccount = .init(id: accountId)
        await reload()
    }

    /// True until the list held for an earlier account has been dropped.
    func holdsAnotherAccountsList(than accountId: String?) -> Bool {
        loadedAccount.map { $0.id != accountId } ?? false
    }

    /// True once repeated empty pages used the automatic budget while the server reports more.
    var needsManualContinuation: Bool {
        pagination.needsManualContinuation
    }
}
