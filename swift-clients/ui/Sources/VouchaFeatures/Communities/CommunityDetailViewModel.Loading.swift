import VouchaAPI
import VouchaLocalization
import VouchaModels

extension CommunityDetailViewModel {
    func load(preservingInviteOperation revision: Int? = nil, preservingResolvedModmail id: String? = nil) async {
        if selectedTab == .applications, applicationRecipientChanged {
            rejectChangedRecipient()
            return
        }
        if revision == nil {
            dismissInviteCode()
        } else if revision != inviteOperationRevision {
            return
        }
        let revision = beginCommunityLoad(resolvedId: id)
        let tab = selectedTab
        guard let client else {
            finishLoadWithoutClient(revision: revision, tab: tab)
            return
        }
        do {
            if isApplicationFormRoute {
                try await loadApplicationRoute(client: client, revision: revision, tab: tab)
            } else {
                try await loadDetailRoute(client: client, revision: revision, tab: tab)
            }
        } catch {
            finishLoad(error, revision: revision, tab: tab)
        }
    }

    func isCurrentCommunityLoad(_ revision: Int, tab: CommunitySurfaceTab) -> Bool {
        communityLoadRevision == revision && selectedTab == tab
    }
}

private extension CommunityDetailViewModel {
    func loadApplicationRoute(client: APIClient, revision: Int, tab: CommunitySurfaceTab) async throws {
        let preview: ApplicationPreview = try await client.send(.community(idOrSlug: slug))
        guard isCurrentCommunityLoad(revision, tab: tab) else { return }
        guard let recipient = preview.application ?? preview.community, !recipient.id.isEmpty,
              !recipient.name.isEmpty, !applicationRecipientChanged,
              applicationRecipientID == nil || applicationRecipientID == recipient.id else {
            rejectChangedRecipient()
            return
        }
        let response: CommunityApplicationQuestionsResponse = try await client.send(
            .communityApplicationQuestions(idOrSlug: recipient.id)
        )
        guard isCurrentCommunityLoad(revision, tab: tab) else { return }
        guard response.questions.allSatisfy({ $0.communityId == recipient.id }) else {
            rejectChangedRecipient()
            return
        }
        applicationRecipientID = recipient.id
        applicationQuestions = response.questions
        summary = CommunityWorkspaceSummary(
            title: .verbatim(recipient.name),
            detail: .message(.nativeSwiftCommunitiesCommunityApplicationInstructions),
            rows: []
        )
        state = .loaded
    }

    func loadDetailRoute(client: APIClient, revision: Int, tab: CommunitySurfaceTab) async throws {
        let detail: CommunityResponse = try await client.send(.community(idOrSlug: slug))
        guard isCurrentCommunityLoad(revision, tab: tab) else { return }
        if tab == .applications, hasApplicationDraft,
           let previous = applicationRecipientID, previous != detail.community.id {
            rejectChangedRecipient()
            return
        }
        communityDetail = detail
        let counts = try await loadVisibleListItemCounts(client: client, detail: detail)
        guard isCurrentCommunityLoad(revision, tab: tab) else { return }
        listItemCounts = counts
        let tabs = visibleTabs(for: detail.community, membership: detail.membership, counts: counts)
        if !tabs.isEmpty, !tabs.contains(tab) {
            selectedTab = tabs.first ?? .posts
            await load()
            return
        }
        let questions = try await loadApplicationQuestionsIfNeeded(client: client, tab: tab)
        guard isCurrentCommunityLoad(revision, tab: tab) else { return }
        applicationQuestions = questions
        try await hydrateVacationPreferenceIfControlsVisible(client: client, tab: tab, revision: revision)
        guard isCurrentCommunityLoad(revision, tab: tab) else { return }
        let canLoad = canLoadSelectedRows(community: detail.community, membership: detail.membership)
        let rows = canLoad
            ? try await loadInitialRows(client: client, tab: tab, revision: revision)
            : []
        guard isCurrentCommunityLoad(revision, tab: tab) else { return }
        // Keep the reloaded community details even if a confirmed reply replaced its message page.
        let keepMessages = canLoad && tab == .modmail && modmailPrimaryLoadRevision == revision
        applyLoadedDetail(detail, tabs: tabs, rows: keepMessages ? summary.rows : rows)
    }

    func applyLoadedDetail(
        _ detail: CommunityResponse,
        tabs: [CommunitySurfaceTab],
        rows: [NativeRouteDestinationRow]
    ) {
        if !hasApplicationDraft { applicationRecipientID = detail.community.id }
        loadedContentTab = selectedTab
        summary = CommunityWorkspaceSummary(
            title: .verbatim(detail.community.name),
            detail: .verbatim(detail.community.markdown ?? detail.community.slug),
            activity: activityText(detail.communityMetrics),
            isMember: detail.membership != nil,
            isOwner: detail.membership?.role == .owner,
            isArchived: detail.community.archivedAt != nil,
            hasPendingApplication: detail.hasPendingApplication == true,
            tabs: tabs,
            rows: rows
        )
        state = .loaded
    }

    func finishLoadWithoutClient(revision: Int, tab: CommunitySurfaceTab) {
        guard isCurrentCommunityLoad(revision, tab: tab) else { return }
        state = .loaded
    }

    func finishLoad(_ error: Error, revision: Int, tab: CommunitySurfaceTab) {
        guard isCurrentCommunityLoad(revision, tab: tab) else { return }
        state = error is CancellationError || Task.isCancelled
            ? .idle
            : .error(UiMessage(.nativeSwiftCommunityStatusUnableToLoadCommunity))
    }

    func beginCommunityLoad(resolvedId: String?) -> Int {
        communityLoadRevision += 1
        pendingModmailRefresh = nil
        resolvedModmailId = resolvedId
        modmailLoadRevision += 1
        modmailPageRequestRevision += 1
        isLoadingMoreModmail = false
        modmailPaginationError = nil
        modmailEndCursor = nil
        modmailRowIds = []
        modmailThreadHeader = nil
        modmailThreadPagination.reset()
        rowPagination.reset()
        modlogReinstate = .init(sendingRowId: modlogReinstate.sendingRowId)
        automodPagination.reset()
        pendingReportPagination.reset()
        moderationTransparencyContinuationToken += 1
        moderationTransparencyBuckets = []
        moderationTransparencyNextCursor = nil
        moderationTransparencyIsLoadingOlder = false
        moderationTransparencyLoadMoreError = nil
        moderationAnalyticsRows = []
        discardModerationResults()
        state = .loading
        return communityLoadRevision
    }
}

private struct ApplicationPreview: Decodable {
    struct Recipient: Decodable {
        let id: String
        let name: String
    }

    let application: Recipient?
    let community: Recipient?
}
