extension RSSFeedListViewModel {
    enum Viewer: Equatable {
        case signedOut
        case signedIn(userId: String?)

        init(isSignedIn: Bool, userId: String?) {
            self = isSignedIn ? .signedIn(userId: userId) : .signedOut
        }
    }

    func load(for next: Viewer) async {
        if let viewer, viewer != next {
            newsScope = .following
            batchLimit = nil
            stopReader()
            reader = nil
            fallbackStoryDestinationsByStoryId = [:]
            startingDiscussionStoryIds = []
            contributionIdentity = .init()
            emailVerificationGate = .init()
            if unreadOnly {
                unreadOnly = false
            } else {
                reset()
            }
            invalidateBookmarkMutations()
        } else if bookmarkEpoch != client.sessionEpoch {
            reset()
        }
        viewer = next
        await load()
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
