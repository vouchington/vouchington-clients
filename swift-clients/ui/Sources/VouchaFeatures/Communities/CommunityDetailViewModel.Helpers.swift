import VouchaAPI
import VouchaCore
import VouchaLocalization
import VouchaModels

extension CommunityDetailViewModel {
    func join() async {
        await perform(
            .joinCommunity(idOrSlug: slug),
            success: UiMessage(.nativeSwiftCommunityStatusJoinedCommunity),
            limit: .membership
        )
    }

    func leave() async {
        await perform(
            .leaveCommunity(idOrSlug: slug),
            success: UiMessage(.nativeSwiftCommunityStatusLeftCommunity)
        )
    }

    func archive() async {
        await perform(
            .archiveCommunity(idOrSlug: slug),
            success: UiMessage(.nativeSwiftCommunityStatusArchivedCommunity)
        )
    }

    func unarchive() async {
        await perform(
            .unarchiveCommunity(idOrSlug: slug),
            success: UiMessage(.nativeSwiftCommunityStatusUnarchivedCommunity)
        )
    }

    func rejectChangedRecipient() {
        communityLoadRevision += 1
        applicationRecipientChanged = true
        statusMessage = nil
        state = .error(UiMessage(.extractedCommunitiesApplicationFormRecipientChanged))
    }

    var hasApplicationDraft: Bool {
        !applicationMessage.isEmpty || !applicationAnswers.isEmpty
    }

    var canApply: Bool {
        !applicationRecipientChanged && state != .loading && applicationRecipientID != nil
    }

    func apply() async {
        guard canApply, let id = applicationRecipientID,
              !id.isEmpty, applicationQuestions.allSatisfy({ $0.communityId == id }) else { return }
        guard hasRequiredApplicationAnswers else {
            state = .error(UiMessage(.nativeSwiftCommunityStatusApplicationAnswersMissing))
            return
        }
        let success = await perform(
            .submitCommunityApplication(
                idOrSlug: slug,
                communityId: id,
                answers: applicationAnswerPayload,
                message: applicationMessage.trimmedOrNil
            ),
            success: UiMessage(.nativeSwiftCommunityStatusApplicationSubmitted)
        )
        if success {
            applicationMessage = ""
            applicationAnswers = [:]
        }
    }

    func invite() async {
        guard !isSubmittingInvite, oneTimeInviteCode == nil else { return }
        let revision = inviteOperationRevision
        let recipient = inviteRecipient.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !recipient.isEmpty else { return }
        guard let client else { return }
        isSubmittingInvite = true
        defer { isSubmittingInvite = false }
        let endpoint = recipient.contains("@")
            ? Endpoint.sendCommunityInvite(idOrSlug: slug, email: recipient)
            : Endpoint.sendCommunityInvite(idOrSlug: slug, username: recipient)
        state = .loading
        let tab = selectedTab
        do {
            let response: CreatedCommunityInviteResponse = try await client.send(endpoint)
            guard revision == inviteOperationRevision, selectedTab == tab else { return }
            statusMessage = UiMessage(.nativeSwiftCommunityStatusInviteSent)
            inviteRecipient = ""
            showInviteCode(response.communityInvite.code)
            await load(preservingInviteOperation: revision)
        } catch {
            guard revision == inviteOperationRevision, selectedTab == tab else { return }
            state = .error(UiMessage(.nativeSwiftCommunityStatusActionFailed))
        }
    }

    @discardableResult
    func perform(
        _ endpoint: Endpoint,
        success: UiMessage,
        limit: CommunityLimit? = nil,
        onCommit: () -> Void = {}
    ) async -> Bool {
        guard let client else { return false }
        state = .loading
        do {
            let _: EmptyResponse = try await client.send(endpoint)
            onCommit()
            statusMessage = success
            await load()
            return true
        } catch let error as VouchaError where error.apiCode == "COMMUNITY_APPLICATION_RECIPIENT_CHANGED" {
            rejectChangedRecipient()
            return false
        } catch {
            state = .error(communityLimitMessage(
                error,
                expected: limit,
                fallback: .nativeSwiftCommunityStatusActionFailed
            ))
            return false
        }
    }

    func activityText(_ metrics: CommunityMetrics?) -> UiVerbatimText {
        let memberCount = metrics?.memberCount ?? 0
        let postCount = metrics?.postCount ?? 0
        let listItemCount = metrics?.listItemCount ?? 0
        return .message(
            .nativeSwiftCommunitiesActivitySummary,
            numberParameters: [
                "members": Double(memberCount),
                "posts": Double(postCount),
                "items": Double(listItemCount)
            ]
        )
    }

    var hasRequiredApplicationAnswers: Bool {
        let payload = applicationAnswerPayload
        return applicationQuestions.allSatisfy { question in
            !question.isRequired || payload[question.id] != nil
        }
    }

    var applicationAnswerPayload: [String: DecodedJSONValue] {
        guard !applicationQuestions.isEmpty else { return applicationAnswers }
        return applicationQuestions.reduce(into: [:]) { payload, question in
            guard let value = applicationAnswers[question.id]?.normalized(for: question.fieldType) else { return }
            payload[question.id] = value
        }
    }

    func loadApplicationQuestionsIfNeeded(
        client: APIClient,
        tab: CommunitySurfaceTab? = nil
    ) async throws -> [CommunityApplicationQuestion] {
        guard isApplicationFormRoute || (tab ?? selectedTab) == .applications else { return [] }
        let response: CommunityApplicationQuestionsResponse = try await client
            .send(.communityApplicationQuestions(idOrSlug: slug))
        return response.questions
    }

    func loadVisibleListItemCounts(
        client: APIClient,
        detail: CommunityResponse
    ) async throws -> CommunityListItemCounts {
        guard canLoadRows(community: detail.community, membership: detail.membership) else {
            return CommunityListItemCounts(topic: 0, rssFeed: 0, post: 0, urlHostname: 0, url: 0)
        }
        let response: CommunityListItemCountsResponse = try await client.send(
            .communityListItemCounts(idOrSlug: slug)
        )
        return response.counts
    }

    func canLoadRows(community: Community, membership: CommunityMember?) -> Bool {
        community.visibility == .public || membership != nil || isAdministrator
    }

    func canLoadSelectedRows(community: Community, membership: CommunityMember?) -> Bool {
        if canLoadRows(community: community, membership: membership) {
            return true
        }
        switch selectedTab {
        case .moderation, .modlog, .moderationAnalytics:
            return isSiteModerator
        case .modmail:
            return isSiteModerator || membership != nil
        default:
            return false
        }
    }
}
