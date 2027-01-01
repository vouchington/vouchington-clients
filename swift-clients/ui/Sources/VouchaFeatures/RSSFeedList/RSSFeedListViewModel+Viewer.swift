extension RSSFeedListViewModel {
    struct Viewer: Equatable {
        let isSignedIn: Bool
        let userId: String?
    }

    func load(for next: Viewer) async {
        if let viewer, viewer != next {
            if unreadOnly {
                unreadOnly = false
            } else {
                reset()
            }
        }
        viewer = next
        await loadIfNeeded()
    }

    /// Load the first page if idle and there is more to load.
    public func load() async {
        await loadIfNeeded()
    }

    /// Fetch the next page and append results.
    public func loadNextPage() async {
        await loadNextFeedPage()
    }
}
