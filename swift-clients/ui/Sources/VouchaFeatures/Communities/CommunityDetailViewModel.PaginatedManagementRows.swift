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
            let actor = entry.actorUserId.flatMap { response.users[$0]?.username } ?? entry.actorUserId
            let target = entry.targetUserId.flatMap { response.users[$0]?.username } ?? entry.targetUserId
            return .init(
                id: result.id,
                row: .init(
                    icon: "list.bullet.rectangle",
                    title: .verbatim(entry.actionType),
                    detail: actor.map { .verbatim(joinedDetailParts([$0, target, entry.reason])) }
                        ?? .message(.nativeSwiftCommunityRowsSystem)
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
            let user = response.users[ban.userId]?.username ?? ban.userId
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
                row: .init(icon: "nosign", title: .verbatim(user), detail: detail)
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
