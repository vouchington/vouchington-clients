import VouchaAPI
import VouchaLocalization
import VouchaModels

extension CommunityDetailViewModel {
    func loadModlogRows(client: APIClient, after: String?) async throws -> CommunityForwardPage {
        let response: CommunityModlogResponse = try await client.send(
            .communityModlog(idOrSlug: slug, after: after)
        )
        let items = response.results.compactMap { result -> CommunityForwardRow? in
            guard let entry = response.moderatorActions[result.id] else { return nil }
            let name = { (userId: String) -> UiVerbatimText in
                let user = response.users[userId]
                return AccountNamePresentation.label(user?.username, user?.displayAccount?.name)
            }
            let reason = entry.reason?.trimmedOrNil.map(UiVerbatimText.userContent)
            let detail = entry.actorUserId.map { actorId in
                UiVerbatimText.joined([name(actorId), entry.targetUserId.map(name), reason].compactMap(\.self))
            }
            return .init(
                id: result.id,
                row: .init(
                    icon: "list.bullet.rectangle",
                    title: .verbatim(entry.actionType),
                    detail: detail ?? .message(.nativeSwiftCommunityRowsSystem)
                )
            )
        }
        return .init(items: items, endCursor: response.pageInfo.endCursor, hasMore: response.pageInfo.hasNextPage)
    }

    func loadBansRows(client: APIClient, after: String?) async throws -> CommunityForwardPage {
        let response: CommunityBansResponse = try await client.send(
            .communityBans(idOrSlug: slug, after: after, limit: 25)
        )
        let items = response.results.compactMap { result -> CommunityForwardRow? in
            guard let ban = response.communityBans[result.id] else { return nil }
            let user = response.users[ban.userId]
            let detail: UiVerbatimText = if let expiresAt = ban.expiresAt {
                .message(
                    ban.reason == nil
                        ? .nativeSwiftCommunityRowsExpires
                        : .nativeSwiftCommunityRowsExpiresWithReason,
                    parameters: ban.reason.map { ["reason": $0] } ?? [:],
                    dateParameters: ["date": .init(expiresAt, dateStyle: .numeric)]
                )
            } else {
                .message(
                    ban.reason == nil
                        ? .nativeSwiftCommunityRowsNoExpiry
                        : .nativeSwiftCommunityRowsNoExpiryWithReason,
                    parameters: ban.reason.map { ["reason": $0] } ?? [:]
                )
            }
            return .init(
                id: result.id,
                row: .init(
                    icon: "nosign",
                    title: AccountNamePresentation.label(user?.displayAccount?.name, user?.username),
                    detail: detail
                )
            )
        }
        return .init(items: items, endCursor: response.pageInfo.endCursor, hasMore: response.pageInfo.hasNextPage)
    }

    func loadRestrictionsRows(client: APIClient, after: String?) async throws -> CommunityForwardPage {
        let status = restrictionStatus
        let response: CommunityRestrictionsResponse = try await client.send(
            .communityRestrictions(idOrSlug: slug, after: after, status: status)
        )
        let items = response.results.compactMap { result -> CommunityForwardRow? in
            guard let restriction = response.communityRestrictions[result.id] else { return nil }
            return .init(
                id: result.id,
                row: .init(
                    icon: "lock.shield",
                    title: .message(restriction.restrictionType.titleKey),
                    detail: restrictionDetail(restriction, in: status)
                )
            )
        }
        return .init(items: items, endCursor: response.pageInfo.endCursor, hasMore: response.pageInfo.hasNextPage)
    }

    private func restrictionDetail(
        _ restriction: CommunityRestriction,
        in status: CommunityRestrictionStatus
    ) -> UiVerbatimText {
        let reason = restriction.reason ?? ""
        switch restriction.outcome(in: status) {
        case .active:
            return .message(.nativeSwiftCommunityRowsActiveWithReason, parameters: ["reason": reason])
        case .lifted:
            return .message(.nativeSwiftCommunityRowsLiftedWithReason, parameters: ["reason": reason])
        case .expired:
            let expired = UiVerbatimText.message(.nativeApiKeysExpired)
            return reason.isEmpty ? expired : .composition([expired, .verbatim(reason)], separator: " · ")
        }
    }
}
