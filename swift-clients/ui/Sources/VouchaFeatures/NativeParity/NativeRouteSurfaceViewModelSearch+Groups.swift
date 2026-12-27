import VouchaLocalization
import VouchaModels

extension OmnisearchGroup {
    var title: UiMessageKey {
        switch self {
        case .people: .sharedCommandSearchGroupsPeople
        case .sources: .sharedCommandSearchGroupsSources
        case .lists: .sharedCommandSearchGroupsLists
        }
    }
}

extension NativeRouteSurfaceViewModel {
    var searchGroups: [OmnisearchGroup] {
        OmnisearchGroup.allCases.filter { $0 != .people || isSignedIn }
    }

    func peopleSection(from response: OmnisearchResponse) -> NativeSearchSection? {
        guard isSignedIn, !response.people.isEmpty else { return nil }
        return NativeSearchSection(
            title: .message(.sharedCommandSearchGroupsPeople),
            rows: response.people.map {
                NativeRouteDestinationRow(
                    id: $0.id, icon: "person", title: .verbatim($0.username),
                    detail: .message(.nativeSwiftProfileProfile), targetPath: "/user/\($0.id)"
                )
            },
            detailDestination: .userProfile
        )
    }

    func sourcesSection(from response: OmnisearchResponse) -> NativeSearchSection? {
        guard !response.sources.isEmpty else { return nil }
        return NativeSearchSection(
            title: .message(.sharedCommandSearchGroupsSources),
            rows: response.sources.map {
                NativeRouteDestinationRow(
                    id: $0.id, icon: "newspaper", title: .verbatim($0.title ?? $0.topic.name),
                    detail: .verbatim($0.homePageUrl?.url ?? $0.rssFeedUrl.url),
                    targetPath: NativeEntityDetailPath.source(
                        feedId: $0.id, topicId: $0.topic.id, topicSlug: $0.topic.slug
                    )
                )
            },
            detailDestination: .sourceDetail
        )
    }

    func listsSection(from response: OmnisearchResponse) -> NativeSearchSection? {
        guard !response.lists.isEmpty else { return nil }
        return NativeSearchSection(
            title: .message(.sharedCommandSearchGroupsLists),
            rows: response.lists.map {
                NativeRouteDestinationRow(
                    id: $0.id, icon: "list.bullet", title: .verbatim($0.name),
                    detail: .message(.nativeSwiftSettingsPublic)
                )
            },
            opensPublicList: true
        )
    }
}
