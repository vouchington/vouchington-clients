import Foundation
import VouchaAPI
import VouchaCore
import VouchaModels

extension NativeRouteSurfaceViewModel {
    func userSharesPage(userId: String, after: String?, client: APIClient) async throws
        -> NativeUserProfileCollectionPage {
        guard let epoch = userProfile.shareEpoch, epoch == client.sessionEpoch else { throw VouchaError.sessionExpired }
        let result: UserProfileShares = try await client.send(.userShares(userId: userId, after: after))
        guard epoch == client.sessionEpoch else { throw VouchaError.sessionExpired }
        let owner = ownsProfileShares && currentUserId == userId
        let shares = result.results.filter {
            if case .hidden = $0.card { return false }
            return ($0.source != nil || owner) && !userProfile.withdrawnShares.contains($0.id)
        }
        return NativeUserProfileCollectionPage(
            collection: .shares(shares, result.sharesVisibility),
            pageInfo: .init(hasNextPage: result.pageInfo.hasNextPage, endCursor: result.pageInfo.endCursor)
        )
    }

    func hidesShares(_ error: VouchaError) -> Bool {
        switch error {
        case .notFound, .unauthorized, .sessionExpired, .forbidden: true
        case let .api(status, _), let .apiMessage(status, _, _): [401, 403, 404].contains(status)
        default: false
        }
    }

    var publicShareFeed: URL? {
        guard let client, userProfile.shareEpoch == client.sessionEpoch,
              case .shares(_, .everyone) = userProfile.collection,
              let id = userProfile.header?.user.id else { return nil }
        return client.baseURL.appending(path: "rss/users").appending(component: id).appending(path: "shared")
    }

    var ownsProfileShares: Bool {
        guard let currentUserId, let client else { return false }
        return isSignedIn && currentUserId == userProfile.header?.user.id
            && userProfile.shareEpoch == client.sessionEpoch && userProfile.scope == .shares
    }

    func withdrawProfileShare(_ id: String) async {
        guard ownsProfileShares, let client, let epoch = userProfile.shareEpoch,
              userProfile.withdrawingShareId == nil, !userProfile.isLoadingMore,
              case let .shares(items, _) = userProfile.collection,
              items.contains(where: { $0.id == id }) else { return }
        userProfile.withdrawingShareId = id
        userProfile.withdrawalFailed = false
        defer { userProfile.withdrawingShareId = nil }
        do {
            let _: EmptyResponse = try await client.send(.deleteShare(distributionId: id), expectedSessionEpoch: epoch)
        } catch VouchaError.notFound {
            // Another device already withdrew this distribution.
        } catch {
            if ownsProfileShares, epoch == client.sessionEpoch { userProfile.withdrawalFailed = true }
            return
        }
        guard ownsProfileShares, epoch == client.sessionEpoch,
              case let .shares(current, audience) = userProfile.collection else { return }
        userProfile.withdrawnShares.insert(id)
        userProfile.collection = .shares(current.filter { $0.id != id }, audience)
        userProfile.pagination.replaceItems(userProfile.collection.paginationItems)
    }
}

extension NativeUserProfileNavigationTarget {
    static func share(_ share: UserProfileShare.Source) -> String? {
        guard UUID(uuidString: share.entityId) != nil else { return nil }
        switch share.entityType {
        case .post:
            guard let kind = share.postType?.routeSegment,
                  NativeRouteCatalogPatterns.postTypes.contains(kind) else { return nil }
            return "/\(kind)/\(share.entityId)"
        case .rssFeedItem:
            guard share.postType == nil else { return nil }
            return "/news?rss_item=\(share.entityId)"
        }
    }
}
