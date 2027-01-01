import Foundation
import VouchaModels

extension SettingsViewModel {
    func apply(identity: PrivateUser, preservePrivacy: Bool = false) {
        if let previousOwnerId = apiKeyRotationOwnerState.lastConfirmedOwnerId,
           previousOwnerId != identity.id {
            invalidateApiKeyRotationOwner()
        }
        if self.identity?.roles.contains("administrator") != identity.roles.contains("administrator") {
            apiKeyLifetimeDays = identity.roles.contains("administrator") ? 30 : 90
        }
        // The phrase was typed for the account shown; it must not delete the next one.
        // A load clears `identity` first, so compare with the last one shown.
        if let shownId = apiKeyRotationOwnerState.lastShownOwnerId, shownId != identity.id { deleteConfirmation = "" }
        apiKeyRotationOwnerState.lastShownOwnerId = identity.id
        if self.identity?.id != identity.id || signInFactors?.isCurrent != true {
            signInFactors?.invalidate()
            if let client, let freshConfirmation {
                signInFactors = SignInFactorSettings(
                    client: client, confirmation: freshConfirmation, accountID: identity.id
                )
            }
        }
        self.identity = identity
        confirmApiKeyRotationOwner(identity.id)
        username = identity.username ?? ""
        displayNameSource = identity.useDisplayNameFrom ?? .username
        profileImageId = identity.profileImageId ?? ""
        savedUiLocale = identity.uiLocale
        uiLocaleController?.update(savedUiLocale: identity.uiLocale)
        guard !preservePrivacy else { return }
        followsVisibility = identity.followsVisibility
        topicFollowsVisibility = identity.topicFollowsVisibility
        rssFeedFollowsVisibility = identity.rssFeedFollowsVisibility
        communityMembershipsVisibility = identity.communityMembershipsVisibility
        followersVisibility = identity.followersVisibility
        sharesVisibility = identity.sharesVisibility
        likesVisibility = identity.likesVisibility
        cardsVisibility = identity.cardsVisibility
        rewardsProgramStatusesVisibility = identity.rewardsProgramStatusesVisibility
        spendingCategoriesVisibility = identity.spendingCategoriesVisibility
        directMessagesAudience = identity.directMessagesAudience
        uiLocale = identity.uiLocale ?? Self.siteDefaultUiLocale
        defaultPostBroadcast = identity.defaultPostBroadcast
        defaultPostPrivacy = identity.defaultPostPrivacy
        processingRestrictedAt = identity.processingRestrictedAt != nil
        thirdPartyMarketing = identity.thirdPartyMarketing ?? false
    }
}
