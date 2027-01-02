import Foundation
import VouchaAPI
import VouchaCore

public extension NativeRouteSurfaceViewModel {
    func load() async {
        guard let client, let destination else { return }
        switch state {
        case .idle, .error:
            break
        case .loading, .loaded:
            return
        }
        guard destination.supportsRemoteNativeSurface, topicExperiencesTopic == nil else { return }

        prepareForLoad(preservingProfileHeader: destination == .userProfile && userProfile.header != nil)
        let moderationTransparencyLoadRevision: Int?
        if destination == .moderationTransparency {
            self.moderationTransparencyLoadRevision += 1
            moderationTransparencyPageRevision += 1
            moderationTransparencyContinuationToken += 1
            moderationTransparencyIsLoadingOlder = false
            moderationTransparencyLoadMoreError = nil
            moderationTransparencyLoadRevision = self.moderationTransparencyLoadRevision
        } else {
            moderationTransparencyLoadRevision = nil
        }
        await performLoad(
            destination: destination,
            client: client,
            moderationTransparencyLoadRevision: moderationTransparencyLoadRevision,
            hackerNewsFilterRevision: hackerNewsFilterRevision
        )
    }

    private func performLoad(
        destination: NativeRouteDestinationIdentifier,
        client: APIClient,
        moderationTransparencyLoadRevision: Int?,
        hackerNewsFilterRevision: Int
    ) async {
        do {
            let loadedForwardRows = try await loadInitialForwardRowsIfSupported(client: client)
            if !loadedForwardRows {
                let loadedRows = try await loadRows(for: destination, client: client)
                guard ownsInitialLoad(moderationTransparencyLoadRevision, filterRevision: hackerNewsFilterRevision)
                else { return }
                // The inline admin reads can swallow cancellation while falling back to public rows.
                // Leave the initial load retryable when the view returns.
                if Task.isCancelled, isAdministrator,
                   (destination == .userProfile && userProfile.scope == .overview) || publicLandingPage != nil {
                    clearAdminAnalytics()
                    state = .idle
                    // A returning view may have already tried to load while this task was unwinding.
                    // Change its task ID so only a mounted route restarts the load.
                    if productSignalsActive { interruptedAdminLoadID = UUID() }
                    return
                }
                rows = loadedRows
            }
            guard ownsInitialLoad(moderationTransparencyLoadRevision, filterRevision: hackerNewsFilterRevision)
            else { return }
            state = .loaded
            if destination == .userProfile, userProfile.scope == .overview {
                recordEntityVisit(.user, id: userProfile.header?.user.id)
            }
            if destination == .topicDetail || destination == .sourceDetail {
                if routeMatch?.path.hasPrefix("/instance/") != true {
                    recordEntityVisit(.topic, id: topicDetailId)
                }
                await appendTopicPreviews(client: client)
            }
        } catch let error as VouchaError {
            guard ownsInitialLoad(moderationTransparencyLoadRevision, filterRevision: hackerNewsFilterRevision)
            else { return }
            state = .error(error)
        } catch {
            guard ownsInitialLoad(moderationTransparencyLoadRevision, filterRevision: hackerNewsFilterRevision)
            else { return }
            state = .error(.api(statusCode: 0, preconditionCode: nil))
        }
    }

    private func ownsInitialLoad(_ revision: Int?, filterRevision: Int) -> Bool {
        filterRevision == hackerNewsFilterRevision
            && (revision == nil || revision == moderationTransparencyLoadRevision)
    }

    private func prepareForLoad(preservingProfileHeader: Bool) {
        state = .loading
        topicPreviewRevision += 1
        sourcePreviewTopicId = nil
        resetBookmarkDestinationResolution()
        bookmarkRows = []
        bookmarkEmbedsByEntityId = [:]
        bookmarkMutationErrorMessage = nil
        currentBookmarkCollection = nil
        crawlHistoryPagination.reset()
        crawlHistoryPrefix = []
        crawlHistorySuffix = []
        crawlHistoryEndpoint = nil
        clearAdminAnalytics()
        pendingLandingAnalytics = nil
        landingAnalyticsRequiresPlan = false
        focusedRssFeedItem = nil
        focusedRssFeedItemContentHtml = nil
        focusedRssFeedItemElection = nil
        focusedRssFeedItemBookmarks = [:]
        articleReadBookmark = nil
        focusedRssFeedItemVote = nil
        focusedRssFeedItemEmbed = nil
        focusedHackerNewsReferences = nil
        hostnameDetailId = nil
        hostnameDetailElection = nil
        hostnameDetailVote = nil
        hostnameVoteInFlight = false
        userProfile.pagination.reset()
        userProfile.collection = .none
        if !preservingProfileHeader {
            userProfile.header = nil
            userProfile.scope = nil
            detailRelationEntityType = nil
            detailRelationEntityId = nil
            detailRelationBookmarks = [:]
            detailRelationErrorMessage = nil
            detailRelationIsSelfProfile = false
            detailUserTags = []
            detailUserTagVotes = [:]
            detailReportTarget = nil
        }
        detailReportOperationGeneration += 1
        detailReportSubmissionState = .idle
        detailReportSuccessPresented = false
        detailReportErrorMessage = nil
        clearPendingReportDraft()
    }
}
