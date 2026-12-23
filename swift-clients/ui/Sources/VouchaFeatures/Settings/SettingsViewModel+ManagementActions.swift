import Foundation
import VouchaAPI
import VouchaCore
import VouchaLocalization
import VouchaModels

public extension SettingsViewModel {
    func revokeApiKey(id: String) async {
        guard let client else { return }
        await mutate {
            let _: EmptyResponse = try await client.send(.revokeMyApiKey(id: id))
            reconcileRevokedApiKey(id: id)
            statusMessage = .message(.nativeSwiftSettingsApiKeyRevoked)
        }
        if activeMainSettingsLoadGeneration == settingsLoadGeneration, case .loaded = state {
            state = .loading
        }
    }

    func requestDataExport() async {
        guard let client, let userIdOrSlug else { return }
        await mutate {
            let response: UserDataRequest = try await client.send(.createUserDataRequest(idOrSlug: userIdOrSlug))
            dataRequest = response
            statusMessage = .message(.nativeSwiftSettingsDataExportRequested)
        }
    }

    func deleteAccount() async {
        guard let client, let userIdOrSlug else { return }
        let invalidationGeneration = apiKeyRotationOwnerState.invalidationGeneration
        guard deleteConfirmation.trimmingCharacters(in: .whitespacesAndNewlines).lowercased() == "delete my account"
        else {
            statusMessage = .message(.nativeSwiftSettingsTypeDeleteToConfirm)
            return
        }

        await mutate {
            let response: DeleteAccountResponse = try await client.send(.deleteUser(idOrSlug: userIdOrSlug))
            guard invalidationGeneration == apiKeyRotationOwnerState.invalidationGeneration else { return }
            statusMessage = .message(
                response.logout
                    ? .nativeSwiftSettingsAccountDeleted
                    : .nativeSwiftSettingsAccountDeletionRequested
            )
            if response.logout {
                invalidateApiKeyRotationOwner(ifGenerationMatches: invalidationGeneration)
                onLogoutRequired()
            }
        }
    }

    func purchaseMembership(priceId _: String) async {
        membershipCheckoutURL = nil
        statusMessage = .message(checkoutNotice(createdSession: false))
    }

    func openMembershipPortal() async {
        membershipPortalURL = nil
        statusMessage = .message(portalNotice(createdSession: false))
    }

    private func checkoutNotice(createdSession: Bool) -> UiMessageKey {
        createdSession
            ? .nativeSwiftSettingsCheckoutSessionCreated
            : .nativeSwiftMembershipNativeBillingUnavailable
    }

    private func portalNotice(createdSession: Bool) -> UiMessageKey {
        createdSession
            ? .nativeSwiftSettingsBillingPortalCreated
            : .nativeSwiftMembershipNativeBillingUnavailable
    }

    func cancelMembership() async {
        guard let client else { return }
        await mutate {
            let _: EmptyResponse = try await client.send(.membershipCancel)
            try await reloadMembership()
            NotificationCenter.default.post(name: .vouchaMembershipEntitlementDidChange, object: nil)
            statusMessage = .message(.nativeSwiftMembershipMembershipCancelled)
        }
    }

    func revokePushSubscription(id: String) async {
        guard let client else { return }
        await mutate {
            let _: EmptyResponse = try await client.send(.revokeMyPushSubscription(id: id))
            reconcileRevokedPushSubscription(id: id)
            statusMessage = .message(.nativeSwiftSettingsPushSubscriptionRevoked)
        }
    }
}
