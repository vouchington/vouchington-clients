extension RSSFeedListViewModel {
    public func isSaved(rssFeedItemId: String) -> Bool {
        savedItemIds.contains(rssFeedItemId)
    }

    public func isHidden(rssFeedItemId: String) -> Bool {
        hiddenItemIds.contains(rssFeedItemId)
    }

    /// A refresh invalidates rollback rows, but not a pending action for the same viewer.
    func resetPageBookmarks() {
        feedGeneration += 1
        if bookmarkEpoch != client.sessionEpoch {
            invalidateBookmarkMutations()
        }
        savedItemIds = savedItemIds.filter { inFlightBookmarkKeys.contains("\($0)|save") }
        hiddenItemIds = hiddenItemIds.filter { inFlightBookmarkKeys.contains("\($0)|hide") }
        bookmarkRevisions = [:]
        skippedPendingHideDeliveriesByItemId = [:]
    }

    func invalidateBookmarkMutations() {
        bookmarkEpoch = client.sessionEpoch
        bookmarkMutationGeneration += 1
        inFlightBookmarkKeys.removeAll()
        savedItemIds.removeAll()
        hiddenItemIds.removeAll()
    }

    /// Only apply flags that have stayed unchanged since the page request began.
    func currentBookmarks(
        _ bookmarks: [String: [String: Bool]]?,
        since revisions: [String: Int]
    ) -> [String: [String: Bool]]? {
        guard var bookmarks else { return nil }
        for (itemId, predicates) in bookmarks {
            bookmarks[itemId] = predicates.filter { predicate, _ in
                let key = "\(itemId)|\(predicate)"
                return !inFlightBookmarkKeys.contains(key) && revisions[key] == bookmarkRevisions[key]
            }
        }
        return bookmarks
    }

    func applyBookmarkState(from bookmarks: [String: [String: Bool]]?) {
        guard let bookmarks else { return }
        for (itemId, predicates) in bookmarks {
            if predicates["save"] == true {
                savedItemIds.insert(itemId)
            }
            if predicates["hide"] == true {
                hiddenItemIds.insert(itemId)
            }
        }
    }
}
