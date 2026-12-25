import VouchaAPI
import VouchaCore
import VouchaLocalization
import VouchaModels

extension CommunityDetailViewModel {
    func loadInitialCommunityAutomodActions(limit: Int) async {
        automodPagination.reset()
        state = .loading
        let revision = communityLoadRevision
        let tab = selectedTab
        await loadCommunityAutomodPage(limit: limit)
        // A newer load, another tab or a newer read of these actions owns the state.
        guard isCurrentCommunityLoad(revision, tab: tab), !automodPagination.isLoading else { return }
        if automodPagination.hasLoadedPage {
            statusMessage = UiMessage(.nativeSwiftCommunityStatusLoadedRecentAutomodActions)
            state = .loaded
        } else {
            state = .error(UiMessage(.nativeSwiftCommunityStatusUnableToLoadRecentAutomodActions))
        }
    }

    func loadMoreCommunityAutomodActions(limit: Int = 10) async {
        await loadCommunityAutomodPage(limit: limit)
    }

    /// Feedback on this loaded action never changes its post.
    func takesLabelOnly(sourceKey: String) -> Bool {
        automodPagination.items.contains { $0.id == sourceKey && $0.labelOnlyState != nil }
    }

    /// The state of a label-only action that nobody has labelled yet.
    func awaitedLabelState(sourceKey: String) -> CommunityAutomodActionCurrentState? {
        automodPagination.items.first { $0.id == sourceKey && !$0.isLabelled }?.labelOnlyState
    }

    /// A held post is approved or rejected in the post queue, and an approved one is removed from its page.
    func labelAutomodAction(sourceKey: String, outcome: CommunityAutomodFeedbackOutcome) async {
        guard state != .loading, awaitedLabelState(sourceKey: sourceKey) != nil else { return }
        let labelled = await perform(
            .recordCommunityAutomodFeedback(
                idOrSlug: slug,
                sourceKey: sourceKey,
                outcome: outcome,
                action: .labelOnly
            ),
            success: UiMessage(.nativeSwiftCommunityStatusRecordedAutomodFeedback)
        )
        guard labelled else { return }
        await loadCommunityAutomodRecentActions()
        statusMessage = UiMessage(.nativeSwiftCommunityStatusRecordedAutomodFeedback)
    }

    private func loadCommunityAutomodPage(limit: Int) async {
        guard let client, let request = automodPagination.beginNextPage() else { return }
        do {
            let response: CommunityAutomodRecentActionsResponse = try await client.send(
                .communityAutomodRecentActions(idOrSlug: slug, after: request.cursor, limit: limit)
            )
            let rows = response.automodActions.map { action in
                CommunityForwardRow(
                    id: action.sourceKey,
                    row: automodRow(action),
                    labelOnlyState: action.currentState.takesLabelOnly ? action.currentState : nil,
                    isLabelled: action.feedbackLabel != nil
                )
            }
            guard automodPagination.complete(
                request,
                items: rows,
                endCursor: response.pageInfo.endCursor,
                hasNextPage: response.pageInfo.hasNextPage
            ) else { return }
            summary.rows = automodPagination.items.map(\.row)
        } catch let error as VouchaError {
            _ = automodPagination.fail(request, error: error)
        } catch {
            _ = automodPagination.fail(request, error: .unexpected(error.localizedDescription))
        }
    }

    private func automodRow(_ action: CommunityAutomodAction) -> NativeRouteDestinationRow {
        let rule: UiVerbatimText? = action.ruleText.flatMap { text in
            text.isEmpty ? nil : UiVerbatimText.message(
                .extractedCommunitiesModQueuePostsAutomodRule2a7d4b18,
                parameters: ["rule": text]
            )
        }
        return NativeRouteDestinationRow(
            id: action.sourceKey,
            icon: action.isFlagged ? "exclamationmark.triangle" : "checkmark.shield",
            title: .verbatim(action.authoredTitle ?? action.title),
            detail: .joined(([
                action.automodAction?.nativeTitle,
                action.currentState.nativeTitle,
                action.confidenceScore.map {
                    .message(.nativeSwiftRouteSurfaceNumberValue, numberParameters: ["value": $0])
                },
                rule
            ] as [UiVerbatimText?]).compactMap { $0 }),
            declaredLanguage: action.declaredLanguage,
            detectedLanguage: action.linguaRsDetectedLanguage
        )
    }
}
