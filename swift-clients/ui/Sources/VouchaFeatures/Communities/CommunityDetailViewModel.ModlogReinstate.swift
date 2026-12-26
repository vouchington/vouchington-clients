import VouchaAPI
import VouchaCore
import VouchaLocalization
import VouchaModels

/// One reinstate at a time, even across reloads, and the answer shown on its row.
struct CommunityModlogReinstateState: Equatable {
    var sendingRowId: String?
    var resultRowId: String?
    var result: UiMessage?
}

struct CommunityApprovalQueueState {
    var revision = 0
    var scrollPosition: CommunityApprovalQueueID?
}

struct CommunityApprovalQueueID: Hashable {
    let slug: String
    let viewer: String?
    let revision: Int
}

extension CommunityDetailViewModel {
    var approvalQueueID: CommunityApprovalQueueID {
        CommunityApprovalQueueID(slug: slug, viewer: currentUserId, revision: approvalQueue.revision)
    }

    func modlogDetails(rowId: String) -> CommunityModlogDetails? {
        rowPagination.items.first { $0.id == rowId }?.modlog
    }

    func reinstateModlogPost(rowId: String) async {
        guard selectedTab == .modlog, let client, modlogReinstate.sendingRowId == nil,
              let sourceKey = modlogDetails(rowId: rowId)?.reinstateSourceKey
        else { return }
        let revision = communityLoadRevision
        modlogReinstate = .init(sendingRowId: rowId)
        // Only this request can hold the slot, so it releases it even when its answer is stale.
        defer { modlogReinstate.sendingRowId = nil }
        do {
            let response: CommunityAutomodFeedbackResponse = try await client.send(
                .recordCommunityAutomodFeedback(
                    idOrSlug: slug,
                    sourceKey: sourceKey,
                    outcome: .falsePositive,
                    action: .reinstate
                )
            )
            guard isCurrentCommunityLoad(revision, tab: .modlog) else { return }
            // The label is saved either way, but the post can stay removed.
            modlogReinstate.resultRowId = rowId
            modlogReinstate.result = UiMessage(reinstateMessageKey(response))
            await refreshModlogRows(client: client, revision: revision)
        } catch {
            guard isCurrentCommunityLoad(revision, tab: .modlog) else { return }
            // A refusal saved nothing. Otherwise the server can have applied a reinstate whose reply is lost,
            // so the history read again decides what is said.
            let refused = isRefusal(error)
            await refreshModlogRows(client: client, revision: revision)
            guard isCurrentCommunityLoad(revision, tab: .modlog),
                  refused || modlogDetails(rowId: rowId)?.reinstateSourceKey != nil
            else { return }
            modlogReinstate.resultRowId = rowId
            modlogReinstate.result = UiMessage(
                .extractedCommunitiesCommunityAutomodReviewPanelFailedToSaveAutomodReviewC1bee2b5
            )
        }
    }

    /// A returned post waits for approval again, so it is not reported as published.
    func reinstateMessageKey(_ response: CommunityAutomodFeedbackResponse) -> UiMessageKey {
        guard response.appliedAction else {
            return .extractedCommunitiesCommunityAutomodReviewPanelPostNotReinstatedC4a8f631
        }
        return response.returnedToQueue == true
            ? .moderationModlogReturnedToQueue
            : .extractedCommunitiesCommunityAutomodReviewPanelPostReinstated7ba8307f
    }

    /// Shows the posts waiting for approval, read again because the returned post is new to them.
    func openReturnedPostQueue() {
        statusMessage = nil
        approvalQueue.revision += 1
        selectedTab = .moderation
        approvalQueue.scrollPosition = approvalQueueID
    }

    private func isRefusal(_ error: Error) -> Bool {
        switch error as? VouchaError {
        case .unauthorized, .forbidden, .notFound, .sessionExpired: true
        case let .api(status, _), let .apiMessage(status, _, _): status != 408 && (400 ..< 500).contains(status)
        default: false
        }
    }

    /// Reads the loaded history again, far enough to keep every row already on screen.
    /// The rows stay as they are when a page fails or repeats a cursor.
    private func refreshModlogRows(client: APIClient, revision: Int) async {
        var rows: [CommunityForwardRow] = []
        var cursors = Set<String>()
        var cursor: String?
        var hasMore = true
        while hasMore, !rows.contains(where: { $0.id == rowPagination.items.last?.id }) {
            guard let page = try? await loadModlogRows(client: client, after: cursor),
                  isCurrentCommunityLoad(revision, tab: .modlog)
            else { return }
            rows += page.items
            hasMore = page.hasMore && page.endCursor != nil
            cursor = page.endCursor
            if hasMore, let cursor, !cursors.insert(cursor).inserted { return }
        }
        rowPagination.reset()
        guard let request = rowPagination.beginNextPage(),
              rowPagination.complete(request, items: rows, endCursor: cursor, hasNextPage: hasMore)
        else { return }
        summary.rows = rowPagination.items.map(\.row)
    }
}
