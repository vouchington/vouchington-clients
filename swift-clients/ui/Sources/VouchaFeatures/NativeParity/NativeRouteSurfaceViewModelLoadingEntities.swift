import Foundation
import VouchaAPI
import VouchaCore
import VouchaLocalization
import VouchaModels

extension NativeRouteSurfaceViewModel {
    func loadEntityRows(for destination: NativeRouteDestinationIdentifier, client: APIClient) async throws
        -> [NativeRouteDestinationRow] {
        if let list = destination.entityListSurface {
            return try await loadGenericListRows(
                client: client,
                kind: list.kind,
                icon: list.icon,
                title: list.title
            )
        }

        return switch destination {
        case .topicDetail:
            try await loadTopicDetailRows(client: client)
        case .domainDetail:
            try await loadHostnameDetailRows(client: client)
        case .urlDetail:
            try await loadUrlDetailRows(client: client)
        case .userProfile:
            try await loadUserProfileRows(client: client)
        case .communityDetail:
            try await loadCommunityDetailRows(client: client)
        case .compare:
            try await loadCompareRows(client: client)
        default:
            []
        }
    }

    var routeEntityId: String {
        routeMatch?.param(
            "id",
            "idOrSlug",
            "idOrHostname",
            "idOrUsername",
            "slug",
            "username"
        ) ?? routeMatch?.path.routeLastSegment ?? ""
    }

    private func loadGenericListRows(
        client: APIClient,
        kind: NativeBrowseKind,
        icon: String,
        title: UiMessageKey
    ) async throws -> [NativeRouteDestinationRow] {
        let response: NativeGenericListResponse = try await client.nativeBrowse(kind: kind, limit: 25)
        let imageConfig = AppConfig(baseURL: client.baseURL, imageBaseURL: client.imageBaseURL)
        if response.results.isEmpty {
            return [row(icon, appText(title), appText(.nativeSwiftRouteSurfaceNoResults))]
        }
        return response.results.enumerated().map { index, result in
            let entity = response.hydratedEntity(for: result)
            let authoredTitle = entity.normalizedAuthoredTitle
            var resultRow = row(
                icon,
                authoredTitle?.text
                    ?? .verbatim(entity.displayTitle(fallback: entity.id.ifNotEmpty ?? String(index + 1))),
                topicBrowseDetail(for: entity, fallback: entity.displayDetail, response: response),
                declaredLanguage: authoredTitle?.declaredLanguage,
                detectedLanguage: authoredTitle?.detectedLanguage,
                imageURL: imageConfig.imageURL(for: entity.logoImagePlacement, width: 96),
                targetPath: kind == .topics ? topicBrowsePath(entity) : nil,
                provenance: entity.provenance,
                staffProvenance: entity.staffProvenance
            )
            if let path = resultRow.targetPath,
               entity.defaultSubpage == "posts" || entity.defaultSubpage == "reviews",
               var match = NativeRouteCatalog.matchingRoute(for: path)?.match {
                match.loadedTopicId = entity.id
                resultRow.topicPostRoute = match
            }
            return resultRow
        }
    }

    private func topicBrowsePath(_ entity: NativeGenericEntity) -> String? {
        guard !entity.id.isEmpty else { return nil }
        let identifier = entity.slug?.ifNotEmpty ?? entity.id
        let base = NativeEntityDetailPath.topic(id: entity.id, slug: identifier, topicType: entity.topicType)
        guard let section = entity.defaultSubpage,
              ["posts", "reviews", "experiences", "news", "latest", "referral-links"].contains(section),
              NativeRouteCatalog.matchingRoute(for: "\(base)/\(section)") != nil else { return base }
        return "\(base)/\(section)"
    }

    private func topicBrowseDetail(
        for entity: NativeGenericEntity,
        fallback: String,
        response: NativeGenericListResponse
    ) -> UiVerbatimText {
        guard response.topics?[entity.id] != nil,
              let election = response.topicElections?[entity.id] else {
            return .verbatim(fallback)
        }
        let myVote = response.electionVotes?[entity.id]?.choice ?? election.myVote
        if let myVote {
            myVotesByTopicId[entity.id] = myVote
        }
        return .joined([
            .count(election.votesCountUp, item: "positiveVote"),
            .count(election.votesCountDown, item: "negativeVote")
        ])
    }

    private func loadTopicDetailRows(client: APIClient) async throws -> [NativeRouteDestinationRow] {
        if routeMatch?.path.hasPrefix("/instance/") == true {
            return try await loadFediverseInstanceDetailRows(client: client)
        }
        let response: NativeTopicDetailResponse = try await client.send(.topic(id: routeEntityId))
        applyTopicDetailResponse(response)
        async let previews = topicPreviewRows(client: client, id: response.topic.id)
        let bookmarks: EntityBookmarksResponse? = await (try? client.send(.bookmarks(
            entityType: "topic",
            entityId: response.topic.id
        )))
        let relationBookmarks = bookmarks?.bookmarks ?? [:]
        detailRelationEntityType = "topic"
        detailRelationEntityId = response.topic.id
        detailRelationBookmarks = relationBookmarks
        detailRelationIsSelfProfile = false
        let entity = response.topic
        let imageConfig = AppConfig(baseURL: client.baseURL, imageBaseURL: client.imageBaseURL)
        let voteSummary = topicVoteSummary(for: entity.id)
        let voteDetail = voteSummary.map {
            .joined([
                .count($0.votesCountUp, item: "positiveVote"),
                .count($0.votesCountDown, item: "negativeVote")
            ])
        } ?? appText(.nativeSwiftRouteSurfaceVoteThisTopic)
        return await [
            row(
                "tag",
                .verbatim(entity.displayTitle(fallback: routeEntityId)),
                .verbatim(entity.displayDetail),
                imageURL: imageConfig.imageURL(for: entity.logoImagePlacement, width: 96),
                provenance: entity.provenance,
                staffProvenance: entity.staffProvenance
            ),
            row("chevron.up.chevron.down", appText(.nativeSwiftRouteSurfaceVote), voteDetail),
            row("doc.text", appText(.nativeSwiftRouteSurfaceTopicPostsAvailable), .verbatim("")),
            topicCollectionRow(response, key: "discussions", title: .nativeSwiftNavigationTitlesPosts, path: "posts"),
            topicCollectionRow(response, key: "reviews", title: .nativeSwiftNavigationTitlesReviews, path: "reviews"),
            topicCollectionRow(response, key: "experiences", title: .nativeDotnetGrowthDataPoints, path: "experiences"),
            row(
                "newspaper",
                appText(.nativeSwiftNavigationTitlesNews),
                appText(.nativeSwiftRouteSurfaceTopicNewsAvailable)
            )
        ] + previews
    }

    private func topicCollectionRow(
        _ response: NativeTopicDetailResponse, key: String, title: UiMessageKey, path: String
    ) -> NativeRouteDestinationRow {
        let metrics = response.topicMetrics
        let capped = key == "discussions" ? metrics?.isVisiblePostsCountCapped : metrics?.isVisibleCountCapped(key)
        return row(
            "doc.text",
            .message(title),
            .app(UiMessage(
                .nativeSwiftRouteSurfaceNumberValue,
                numberParameters: ["value": Double(key == "discussions" ? metrics?.visiblePostsCount ?? 0 : metrics?
                        .visibleCount(key) ?? 0)],
                cappedNumberParameters: response.countsAreMinimum == true || capped == true ? ["value"] : []
            )),
            targetPath: "/topic/\(response.topic.slug ?? response.topic.id)/\(path)"
        )
    }

}
