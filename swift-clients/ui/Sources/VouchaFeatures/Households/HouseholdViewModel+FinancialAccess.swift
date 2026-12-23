import Foundation
import VouchaCore
import VouchaLocalization
import VouchaModels

struct HouseholdFinancialAccessNotice: Equatable {
    let message: UiMessageKey
    /// The server's reason, when it refused the change.
    var detail: UiVerbatimText?
    var isFailure: Bool {
        message == .settingsHouseholdFinancialAccessUpdateFailed
    }

    static func changed(_ granted: Bool) -> Self {
        Self(message: granted
            ? .settingsHouseholdFinancialAccessAllowedToast
            : .settingsHouseholdFinancialAccessRemovedToast)
    }

    static func failed(detail: UiVerbatimText? = nil) -> Self {
        Self(message: .settingsHouseholdFinancialAccessUpdateFailed, detail: detail)
    }
}

extension HouseholdViewModel {
    /// Changes the signed-in member's own consent. Consent is to the owner, so the answer applies to
    /// every household shared with that owner.
    func setFinancialAccess(_ granted: Bool, membershipId: String, householdId: String) async {
        guard let section = sections.first(where: { $0.id == householdId && !$0.isOwned }),
              section.members.contains(where: { $0.id == membershipId && $0.financialAccessGranted != nil })
        else { return }
        let ownerId = section.household.ownerId
        guard financialAccessPendingOwnerIds.insert(ownerId).inserted else { return }
        defer { financialAccessPendingOwnerIds.remove(ownerId) }
        for index in sharedSectionIndices(ownerId: ownerId) {
            financialAccessNotices[sections[index].id] = nil
        }
        do {
            try await service.setFinancialAccess(householdId: householdId, granted: granted)
            await applyFinancialAccess(granted, ownerId: ownerId)
            financialAccessNotices[householdId] = .changed(granted)
        } catch {
            if error.isRefusal {
                financialAccessNotices[householdId] = .failed(detail: .verbatim(error.householdMessage))
                return
            }
            // The server may have applied the change, so only a fresh read can be shown.
            await rereadFinancialAccess(ownerId: ownerId)
            let confirmed = sections.first { $0.id == householdId }?
                .members.first { $0.id == membershipId }?
                .financialAccessGranted
            financialAccessNotices[householdId] = confirmed == granted ? .changed(granted) : .failed()
        }
    }

    private func applyFinancialAccess(_ granted: Bool, ownerId: String) async {
        var unread: Set<String> = []
        for index in sharedSectionIndices(ownerId: ownerId) {
            if sections[index].members.isEmpty {
                sections[index].resetForReload()
                unread.insert(sections[index].id)
            } else {
                sections[index].applyFinancialAccess(granted)
            }
        }
        await loadInitialMemberships(householdIds: unread)
    }

    private func rereadFinancialAccess(ownerId: String) async {
        var householdIds: Set<String> = []
        for index in sharedSectionIndices(ownerId: ownerId) {
            sections[index].resetForReload()
            householdIds.insert(sections[index].id)
        }
        await loadInitialMemberships(householdIds: householdIds)
    }

    private func sharedSectionIndices(ownerId: String) -> [Int] {
        sections.indices.filter { !sections[$0].isOwned && sections[$0].household.ownerId == ownerId }
    }
}

private extension Error {
    /// The server answered that it did not make the change. Anything else leaves the result unknown.
    var isRefusal: Bool {
        switch asVouchaError {
        case .unauthorized, .sessionExpired, .forbidden, .notFound: true
        case let .api(status, _), let .apiMessage(status, _, _): (400 ..< 500).contains(status) && status != 408
        default: false
        }
    }
}
