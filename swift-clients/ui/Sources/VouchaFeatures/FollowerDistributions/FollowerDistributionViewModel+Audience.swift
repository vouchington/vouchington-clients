import VouchaAPI
import VouchaCore

extension FollowerDistributionViewModel {
    var sessionEpoch: UInt64 {
        sessionScope.epoch
    }

    func resumeAfterFailedSignOut(_ epoch: UInt64?) -> Bool {
        guard let epoch, epoch != sessionEpoch,
              client.readEpoch(accountId: currentUserId, scope: sessionScope) == epoch else { return false }
        contextGeneration += 1
        sessionScope.epoch = epoch
        isSharing = false
        isSending = false
        resetSendSheet()
        return true
    }

    func invalidateAudience() {
        audienceRequest += 1
        verifiedAudience = nil
        checkingAudience = false
    }

    func checkAudience() async {
        invalidateAudience()
        guard canWrite else { return }
        let request = audienceRequest
        checkingAudience = true
        defer {
            if request == audienceRequest { checkingAudience = false }
        }
        do {
            let response: NativeIdentityResponse = try await client.send(
                .myIdentity, expectedSessionEpoch: sessionEpoch
            )
            guard request == audienceRequest, !Task.isCancelled, canWrite else { return }
            guard response.identity.id == currentUserId, response.identity.suspendedAt == nil,
                  let audience = ProfileShareAudience(
                      userId: currentUserId, audience: response.identity.sharesVisibility
                  ) else { throw VouchaError.forbidden(preconditionCode: nil) }
            verifiedAudience = audience
            error = nil
        } catch {
            if request == audienceRequest { self.error = vouchaError(error) }
        }
    }

    func confirmShare(withNote: Bool) async -> Bool {
        guard let displayed = verifiedAudience, !isSharing, !checkingAudience else { return false }
        let expectedRequest = audienceRequest + 1
        await checkAudience()
        guard expectedRequest == audienceRequest, displayed == verifiedAudience, !Task.isCancelled else { return false }
        return await share(withNote: withNote)
    }
}
