import VouchaAPI
import VouchaLocalization
import VouchaModels

extension CommunityBanState {
    var titleKey: UiMessageKey {
        switch self {
        case .active: .moderationCommunityBansActive
        case .lifted: .moderationCommunityBansLifted
        case .expired: .moderationCommunityBansExpired
        }
    }
}

extension CommunityDetailViewModel {
    func banState(_ ban: CommunityBan) -> CommunityBanState {
        // Reading the revision makes a view read the clock again after a refusal.
        _ = banStateRevision
        return ban.state(at: now())
    }

    /// Lift-all is offered for an account only while one of its listed bans is active.
    func hasActiveBan(userId: String) -> Bool {
        activeBans.contains { $0.userId == userId && banState($0) == .active }
    }

    /// Only a listed ban that is active in every list holding it can be lifted.
    func canLift(banId: String) -> Bool {
        var copies = (banHistory + activeBans).filter { $0.id == banId }
        if let listed = listedBans[banId] { copies.append(listed) }
        return !copies.isEmpty && copies.allSatisfy { banState($0) == .active }
    }

    /// Redraws every shown state, including the Bans tab rows, which were worded when they loaded.
    func rebuildBanStates() {
        banStateRevision += 1
        guard selectedTab == .bans, rowPagination.items.contains(where: { listedBans[$0.id] != nil }) else { return }
        refreshBanRows()
        summary.rows = rowPagination.items.map(\.row)
    }

    func refreshBanRows() {
        rowPagination.replaceItems(rowPagination.items.map { item in
            guard let ban = listedBans[item.id] else { return item }
            return CommunityForwardRow(
                id: item.id,
                row: .init(
                    id: item.row.id,
                    icon: item.row.icon,
                    title: item.row.titleText,
                    detail: banRowDetail(ban)
                )
            )
        })
    }

    /// An ended ban shows the date it ended, never "Expires".
    func banRowDetail(_ ban: CommunityBan) -> UiVerbatimText {
        let state = banState(ban)
        var parts = [UiVerbatimText.message(state.titleKey)]
        switch state {
        case .active:
            parts.append(activeBanTerm(ban))
        case .lifted, .expired:
            if let reason = ban.reason { parts.append(.userContent(reason)) }
            if let ended = state == .lifted ? ban.liftedAt : ban.expiresAt {
                parts.append(.message(
                    .nativeSwiftRouteSurfaceDateValue,
                    dateParameters: ["date": .init(ended, dateStyle: .numeric)]
                ))
            }
        }
        return .joined(parts)
    }

    private func activeBanTerm(_ ban: CommunityBan) -> UiVerbatimText {
        let parameters = ban.reason.map { ["reason": $0] } ?? [:]
        guard let expiresAt = ban.expiresAt else {
            return .message(
                ban.reason == nil ? .nativeSwiftCommunityRowsNoExpiry : .nativeSwiftCommunityRowsNoExpiryWithReason,
                parameters: parameters
            )
        }
        return .message(
            ban.reason == nil ? .nativeSwiftCommunityRowsExpires : .nativeSwiftCommunityRowsExpiresWithReason,
            parameters: parameters,
            dateParameters: ["date": .init(expiresAt, dateStyle: .numeric)]
        )
    }
}
