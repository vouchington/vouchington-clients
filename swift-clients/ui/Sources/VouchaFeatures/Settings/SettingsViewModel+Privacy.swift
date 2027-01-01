import VouchaAPI
import VouchaAuth
import VouchaModels

struct PrivacySave: Equatable {
    let owner: String
    let epoch: UInt64
    let ownerGeneration: Int
}

public extension SettingsViewModel {
    func savePrivacy(session: SessionManager? = nil) async {
        guard privacySave == nil, let client, let userIdOrSlug else { return }
        let epoch = client.sessionEpoch
        let ownerGeneration = apiKeyRotationOwnerState.invalidationGeneration
        guard session == nil || session?.currentUserId == userIdOrSlug else { return }
        let save = PrivacySave(owner: userIdOrSlug, epoch: epoch, ownerGeneration: ownerGeneration)
        privacySave = save
        let generation = settingsLoadGeneration
        state = .loading
        statusMessage = nil
        defer {
            if privacySave == save {
                privacySave = nil
                if generation == settingsLoadGeneration, isLoading { state = .loaded }
            }
        }
        do {
            let response: SettingsUserResponse = try await client.send(
                .updateUser(
                    idOrSlug: userIdOrSlug,
                    cardsVisibility: cardsVisibility,
                    rewardsProgramStatusesVisibility: rewardsProgramStatusesVisibility,
                    spendingCategoriesVisibility: spendingCategoriesVisibility,
                    followsVisibility: followsVisibility,
                    topicFollowsVisibility: topicFollowsVisibility,
                    rssFeedFollowsVisibility: rssFeedFollowsVisibility,
                    communityMembershipsVisibility: communityMembershipsVisibility,
                    followersVisibility: followersVisibility,
                    sharesVisibility: sharesVisibility == identity?.sharesVisibility ? nil : sharesVisibility,
                    likesVisibility: likesVisibility,
                    directMessagesAudience: directMessagesAudience,
                    defaultPostBroadcast: defaultPostBroadcast,
                    defaultPostPrivacy: defaultPostPrivacy,
                    processingRestrictedAt: processingRestrictedAt,
                    thirdPartyMarketing: thirdPartyMarketing,
                    uiLocale: uiLocaleForPrivacySave(),
                    clearUiLocale: shouldClearUiLocaleForPrivacySave()
                ), expectedSessionEpoch: epoch
            )
            guard response.user.id == userIdOrSlug, ownsPrivacySave(save, session: session) else { return }
            privacySaveRevision += 1
            session?.applySavedShareAudience(response.user, epoch: epoch)
            apply(identity: response.user)
            statusMessage = .message(.nativeSwiftSettingsPrivacySaved)
        } catch {
            guard ownsPrivacySave(save, session: session) else { return }
            presentMutationFailure(error)
        }
    }

    private func ownsPrivacySave(_ save: PrivacySave, session: SessionManager?) -> Bool {
        privacySave == save && client?.sessionEpoch == save.epoch &&
            apiKeyRotationOwnerState.invalidationGeneration == save.ownerGeneration &&
            (userIdOrSlug ?? apiKeyRotationOwnerState.lastShownOwnerId) == save.owner &&
            (session == nil || session?.currentUserId == save.owner)
    }
}
