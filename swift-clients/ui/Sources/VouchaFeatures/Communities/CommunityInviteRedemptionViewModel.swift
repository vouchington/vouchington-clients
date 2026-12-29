import Foundation
import Observation
import VouchaAPI
import VouchaCore
import VouchaLocalization
import VouchaModels

@Observable
@MainActor
final class CommunityInviteRedemptionViewModel {
    private let client: APIClient?
    let code: String
    private(set) var state: CommunitySurfaceState = .idle
    private(set) var statusMessage: UiMessage?

    private(set) var communityName: String?
    private(set) var previewed = false
    private(set) var unavailable = false
    var byId: Bool {
        code.hasPrefix("id-")
    }

    var canDecide: Bool {
        statusMessage == nil && state != .loading && !unavailable && (!byId || communityName != nil)
    }

    init(client: APIClient?, code: String) {
        self.client = client
        self.code = code
    }

    func preview() async {
        guard let client, !previewed, !unavailable, state != .loading, statusMessage == nil else { return }
        if byId, UUID(uuidString: String(code.dropFirst(3))) == nil {
            markUnavailable()
            return
        }
        state = .loading
        do {
            let preview: CommunityInvitePreview = try await client.send(.previewCommunityInvite(token: code))
            guard !Task.isCancelled else {
                state = .idle
                return
            }
            previewed = true
            communityName = preview.name
            if byId, preview.name?.isEmpty != false {
                markUnavailable()
                return
            }
            state = .idle
        } catch {
            state = byId && !Task.isCancelled
                ? .error(UiMessage(.nativeSwiftCommunityStatusUnableToLoadCommunity))
                : .idle
        }
    }

    private func markUnavailable() {
        unavailable = true
        communityName = nil
        state = .error(UiMessage(.nativeSwiftCommunityStatusUnableToRedeemInvite))
    }

    func redeem(accept: Bool = true) async {
        guard let client, canDecide, accept || byId else { return }
        state = .loading
        do {
            if byId {
                let _: CommunityInviteDecision = try await client.send(
                    .decideCommunityInvite(invitationId: String(code.dropFirst(3)), accept: accept)
                )
            } else {
                let _: CommunityInviteRedemptionResponse = try await client.send(.redeemCommunityInviteCode(code: code))
            }
            statusMessage = UiMessage(accept ? .nativeSwiftCommunityStatusInviteRedeemed :
                .extractedCommunitiesInviteItemDeclinedDce083a2)
            state = .loaded
        } catch {
            if byId, let apiError = error as? VouchaError {
                switch apiError {
                case .notFound, .api(404, _), .apiMessage(404, _, _):
                    markUnavailable()
                    return
                default: break
                }
            }
            state = .error(communityLimitMessage(
                error,
                expected: .membership,
                fallback: accept ? .nativeSwiftCommunityStatusUnableToRedeemInvite :
                    .nativeSwiftCommunityStatusActionFailed
            ))
        }
    }
}
