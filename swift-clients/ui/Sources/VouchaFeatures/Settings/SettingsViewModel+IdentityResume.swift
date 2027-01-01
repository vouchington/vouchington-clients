import Foundation
import VouchaAPI
import VouchaCore
import VouchaModels

struct IdentityResumeState {
    var epoch: UInt64?
    var attempt: UUID?
    var failed = false
}

extension SettingsViewModel {
    var canShowVerification: Bool {
        guard let client, let epoch = identityResume.epoch else { return false }
        return client.sessionEpoch == epoch && client.accountConfirmationContext() != nil &&
            identity?.verificationStatus == "identity_pending"
    }

    func resumeVerification(open: @MainActor (URL) async -> Bool) async {
        guard canShowVerification, let client, let epoch = identityResume.epoch,
              identityResume.attempt == nil, !Task.isCancelled else { return }
        let attempt = UUID()
        identityResume.attempt = attempt
        identityResume.failed = false
        defer {
            if identityResume.attempt == attempt { identityResume.attempt = nil }
        }
        func current() -> Bool {
            !Task.isCancelled && identityResume.attempt == attempt && canShowVerification
        }
        do {
            let response: IdentityVerificationSessionResponse = try await client.send(
                .identityVerificationSession, expectedSessionEpoch: epoch
            )
            guard current() else { return }
            guard let url = Self.verificationDestination(response.url) else {
                identityResume.failed = true
                return
            }
            let accepted = await open(url)
            if current() { identityResume.failed = !accepted }
        } catch VouchaError.api(409, _), VouchaError.apiMessage(409, _, _) {
            guard current() else { return }
            // Refresh just the action. Applying the whole identity would reset unsaved settings.
            let latest: SettingsIdentityResponse? = try? await client.send(.myIdentity, expectedSessionEpoch: epoch)
            guard current() else { return }
            updateVerificationAction(from: latest)
        } catch {
            if current() { identityResume.failed = true }
        }
    }

    private func updateVerificationAction(from latest: SettingsIdentityResponse?) {
        if let latest, latest.identity.id == identity?.id, latest.identity.verificationStatus != "identity_pending" {
            identityResume = IdentityResumeState()
        } else {
            identityResume.failed = true
        }
    }

    private static func verificationDestination(_ value: String) -> URL? {
        guard let parts = URLComponents(string: value), parts.scheme?.lowercased() == "https",
              parts.percentEncodedHost?.lowercased() == "verify.stripe.com",
              parts.user == nil, parts.password == nil, parts.port == nil || parts.port == 443
        else { return nil }
        return parts.url
    }
}
