import VouchaAPI
import VouchaCore
import VouchaModels

public extension PostsListViewModel {
    /// Fetch the next page and append results.
    func loadNextPage() async {
        guard let request = pagination.beginNextPage() else { return }
        await loadPages(startingWith: request)
    }
}

extension PostsListViewModel {
    /// Follows `has_next_page: true` through pages that add no rows, up to
    /// `CursorPaginationLimits.maxConsecutiveEmptyPages`.
    private func loadPages(startingWith first: CursorPageRequest) async {
        var request = first
        while await loadPage(request), let next = pagination.continueThroughEmptyPage() {
            request = next
        }
    }

    /// Returns true when the page was committed to the list.
    private func loadPage(_ request: CursorPageRequest) async -> Bool {
        do {
            let endpoint = feedEndpoint(after: request.cursor)
            let page: PostsPage = try await client.send(endpoint)
            guard pagination.isCurrent(request) else { return false }
            return apply(page, to: request)
        } catch {
            if Task.isCancelled {
                pagination.cancel(request)
            } else {
                let failure = (error as? VouchaError) ?? .api(statusCode: 0, preconditionCode: nil)
                pagination.fail(request, error: failure)
            }
            return false
        }
    }

    private func apply(_ page: PostsPage, to request: CursorPageRequest) -> Bool {
        let listed = Dictionary(uniqueKeysWithValues: items.map { ($0.id, $0) })
        var sharers: [String: FeedShare] = [:]
        var seen = Set(listed.keys)
        var refreshed: [String: Post] = [:]
        let newItems = page.results.compactMap { result -> Post? in
            guard let id = result.entityId ?? result.id, let base = page.posts[id] else { return nil }
            if seen.insert(base.id).inserted {
                sharers[base.id] = FeedShare(
                    deliveryType: result.deliveryType, sharedById: result.sharedById, users: page.users,
                    note: result.note
                )
            }
            let previous = listed[base.id]
            let post = base.hydrated(
                renderedHtml: page.markdownToHtml?[base.id],
                metrics: page.postsMetrics[base.id],
                election: previous?.election ?? page.postElections[base.id],
                voteChoice: previous?.election == nil ? page.electionVotes?[base.id]?.choice : nil
            )
            if previous != nil {
                refreshed[base.id] = post
                return nil
            }
            if let myVote = post.election?.myVote {
                myVotesByPostId[base.id] = myVote
            }
            applyBookmarkState(for: base.id, from: page.bookmarks)
            return post
        }
        // A missing or already requested cursor cannot advance, so the list ends there.
        let endCursor = page.pageInfo.endCursor
        let advances = endCursor.map { $0 != request.cursor && !requestedCursors.contains($0) } ?? false
        guard pagination.complete(
            request,
            items: newItems,
            endCursor: endCursor,
            hasNextPage: page.pageInfo.hasNextPage && advances
        ) else { return false }
        // An overlap can revoke a placement without adding a row. Keep cursor accounting
        // based on additions and update content at the post's original position.
        if !refreshed.isEmpty {
            pagination.replaceItems(items.map { refreshed[$0.id] ?? $0 })
        }
        recordSidecars(of: page, cursor: request.cursor, sharers: sharers)
        return true
    }

    private func recordSidecars(of page: PostsPage, cursor: String?, sharers: [String: FeedShare]) {
        sharesByPostId.merge(sharers) { current, _ in current }
        guard let cursor else {
            postEmbedsByPostId = page.postLinkEmbeds ?? [:]
            hackerNewsReferencesByPostId = page.postHackerNewsReferences ?? [:]
            return
        }
        requestedCursors.insert(cursor)
        postEmbedsByPostId.merge(page.postLinkEmbeds ?? [:]) { _, new in new }
        hackerNewsReferencesByPostId.merge(page.postHackerNewsReferences ?? [:]) { _, new in new }
    }

    func feedEndpoint(after cursor: String?) -> Endpoint {
        if isFeed {
            return .posts(
                feedType: feedType,
                after: cursor,
                postTypes: filter.postTypes,
                timeRange: PostTimeRange.lastWeek.rawValue
            )
        }
        return .postsFeed(
            postTypes: filter.postTypes,
            timeRange: selectedTimeRange.rawValue,
            hasHackerNewsReferences: hasHackerNewsReferences && isHackerNewsFilterVisible ? true : nil,
            sort: "hot",
            after: cursor
        )
    }

    private func applyBookmarkState(for postId: String, from bookmarks: [String: [String: Bool]]?) {
        guard let predicates = bookmarks?[postId] else { return }
        if predicates["save"] == true {
            savedPostIds.insert(postId)
        }
        if predicates["hide"] == true {
            hiddenPostIds.insert(postId)
        }
    }
}
