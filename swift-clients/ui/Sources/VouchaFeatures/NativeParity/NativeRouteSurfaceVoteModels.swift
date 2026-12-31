import VouchaAPI
import VouchaLocalization
import VouchaModels

struct NativeTopicDetailResponse: Decodable {
    let topicParents: [NativeGenericEntity]?
    let topicChildren: [NativeGenericEntity]?
    let topicParentsTotalCount: Int?
    let topicChildrenTotalCount: Int?
    let topicParentsPageInfo: Page<TopicSearchResult>.PageInfo?
    let topicChildrenPageInfo: Page<TopicSearchResult>.PageInfo?
    let topic: NativeGenericEntity
    let countsAreMinimum: Bool?
    let topicMetrics: TopicViewerMetrics?
    let topicElection: TopicElection?
    let electionVote: NativeViewerVote?
}

typealias NativeViewerVote = ElectionVote

extension NativeRouteDestinationIdentifier {
    var entityListSurface: NativeEntityListSurface? {
        switch self {
        case .topicsBrowse:
            .init(kind: .topics, icon: "tag", title: .nativeSwiftNavigationTitlesTopics)
        case .domainsBrowse:
            .init(
                kind: .hostnames,
                icon: "globe",
                title: .nativeSwiftRouteMetadataMainDomainsBrowseDomainsTitle
            )
        case .urlsBrowse:
            .init(kind: .urls, icon: "link", title: .nativeSwiftRouteMetadataMainUrlsBrowseUrlsTitle)
        case .usersBrowse:
            nil
        default:
            nil
        }
    }
}
