import Foundation
import Observation
import VouchaAPI
import VouchaCore
import VouchaLocalization
import VouchaModels

@Observable
@MainActor
final class HouseholdInvitationsViewModel {
    let service: any HouseholdInvitationServicing
    let householdId: String?
    var pagination = CursorPaginationState<HouseholdInvitation>()
    var username = ""
    var relationship = ""
    var busyIds: Set<String> = []
    var isSending = false
    var message: UiMessageKey?
    var dismissedIds: Set<String> = []

    var invitations: [HouseholdInvitation] {
        pagination.items.filter {
            !dismissedIds.contains($0.id) && $0.acceptedAt == nil && $0.declinedAt == nil && $0.revokedAt == nil
        }
    }

    init(service: any HouseholdInvitationServicing, householdId: String? = nil) {
        self.service = service
        self.householdId = householdId
    }

    func load() async {
        guard let request = pagination.beginInitialPageIfNeeded() else { return }
        await loadPage(request)
    }

    func loadNext() async {
        guard let request = pagination.beginNextPage() else { return }
        await loadPage(request)
    }

    private func loadPage(_ request: CursorPageRequest) async {
        do {
            let page: HouseholdInvitationPage = if let householdId {
                try await service.sent(householdId: householdId, after: request.cursor, limit: 25)
            } else {
                try await service.received(after: request.cursor, limit: 25)
            }
            pagination.complete(
                request,
                items: page.results,
                endCursor: page.pageInfo.endCursor,
                hasNextPage: page.pageInfo.hasNextPage
            )
        } catch {
            if Task.isCancelled {
                pagination.cancel(request)
            } else {
                pagination.fail(request, error: error.asVouchaError)
            }
        }
    }

    func send() async {
        let draft = (username, relationship)
        let username = username.trimmingCharacters(in: .whitespacesAndNewlines)
        guard let householdId, !username.isEmpty, !isSending else { return }
        isSending = true
        message = nil
        defer { isSending = false }
        do {
            let relationship = relationship.trimmingCharacters(in: .whitespacesAndNewlines)
            let requested = relationship.isEmpty ? nil : relationship
            let invitation = try await service.invite(
                householdId: householdId,
                username: username,
                relationship: requested
            )
            if invitation.relationship == requested {
                if draft == (self.username, self.relationship) {
                    self.username = ""
                    self.relationship = ""
                }
                message = .settingsHouseholdInvitationsInvitationSent
            } else {
                message = .settingsHouseholdInvitationsDifferentRelationship
            }
            // Keep every loaded page and its cursor; only fetch when nothing has loaded yet.
            await load()
            dismissedIds.remove(invitation.id)
            pagination.replaceItems([invitation] + pagination.items.filter { $0.id != invitation.id })
        } catch {
            message = switch error.asVouchaError.apiCode {
            case "HOUSEHOLD_INVITATION_SELF": .settingsHouseholdInvitationsInviteSelf
            case "HOUSEHOLD_INVITEE_ALREADY_MEMBER": .settingsHouseholdInvitationsAlreadyMember
            default: .settingsHouseholdInvitationsInvitationSendFailed
            }
        }
    }

    enum Action {
        case accept, decline, revoke
    }

    func update(
        _ invitation: HouseholdInvitation,
        action: Action,
        reloadHouseholds: () async -> Void = {}
    ) async {
        guard invitations.contains(where: { $0.id == invitation.id }),
              (householdId != nil) == (action == .revoke),
              busyIds.insert(invitation.id).inserted
        else { return }
        message = nil
        defer { busyIds.remove(invitation.id) }
        do {
            switch action {
            case .accept:
                _ = try await service.accept(invitationId: invitation.id)
                message = .settingsHouseholdInvitationsInvitationAccepted
            case .decline:
                try await service.decline(invitationId: invitation.id)
                message = .settingsHouseholdInvitationsInvitationDeclined
            case .revoke:
                guard let householdId else { return }
                try await service.revoke(householdId: householdId, invitationId: invitation.id)
                message = .settingsHouseholdInvitationsInvitationRevoked
            }
            dismissedIds.insert(invitation.id)
            if action == .accept { await reloadHouseholds() }
        } catch where error.asVouchaError.apiCode == "HOUSEHOLD_INVITATION_NOT_PENDING" {
            dismissedIds.insert(invitation.id)
            message = .settingsHouseholdInvitationsNoLongerPending
            await reloadHouseholds()
        } catch {
            let limit = action == .accept ? error.householdLimitMessage(creating: false) : nil
            message = limit ?? .settingsHouseholdInvitationsInvitationUpdateFailed
        }
    }
}
