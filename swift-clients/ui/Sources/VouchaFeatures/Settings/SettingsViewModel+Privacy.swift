import VouchaAPI
import VouchaAuth
import VouchaModels

public extension SettingsViewModel {
    func savePrivacy(session: SessionManager? = nil) async {
        guard let client, let userIdOrSlug else { return }
        let epoch = client.sessionEpoch
        let ownerGeneration = apiKeyRotationOwnerState.invalidationGeneration
        guard session == nil || session?.currentUserId == userIdOrSlug else { return }
        await mutate {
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
                )
            )
            guard client.sessionEpoch == epoch, response.user.id == userIdOrSlug,
                  ownerGeneration == apiKeyRotationOwnerState.invalidationGeneration,
                  (self.userIdOrSlug ?? apiKeyRotationOwnerState.lastShownOwnerId) == userIdOrSlug,
                  session == nil || session?.currentUserId == userIdOrSlug else { return }
            privacySaveRevision += 1
            session?.applySavedShareAudience(response.user, epoch: epoch)
            apply(identity: response.user)
            statusMessage = .message(.nativeSwiftSettingsPrivacySaved)
        }
    }
}
