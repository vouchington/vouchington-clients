import SwiftUI
import VouchaAPI
import VouchaLocalization

enum NewsScope: String, CaseIterable {
    case following = "any"
    case sources = "follow_rss_feeds"
    case topics = "follow_topics"
    case people = "follow_users"
    case communities = "follow_communities"

    var title: UiMessageKey {
        switch self {
        case .following: .nativeSwiftNavigationTitlesFollowing
        case .sources: .navSources
        case .topics: .nativeSwiftNavigationTitlesTopics
        case .people: .nativeSwiftRouteFamilyDirectoryPeopleTitle
        case .communities: .nativeSwiftNavigationTitlesCommunities
        }
    }
}

extension RSSFeedListViewModel {
    func selectNewsScope(_ next: NewsScope) async {
        guard contentType == .news, feedSource == .your, newsScope != next,
              case .signedIn = viewer else { return }
        newsScope = next
        await reload()
    }
}

struct NewsScopePicker: View {
    @Environment(\.locale) private var locale
    let model: RSSFeedListViewModel

    var body: some View {
        Picker(UiMessages.string(.nativeSwiftNavigationTitlesNews, locale: locale), selection: Binding(
            get: { model.newsScope },
            set: { next in Task { await model.selectNewsScope(next) } }
        )) {
            ForEach(NewsScope.allCases, id: \.self) { scope in
                Text(UiMessages.string(scope.title, locale: locale)).tag(scope)
            }
        }
        .pickerStyle(.menu)
        .accessibilityIdentifier("rss-news-scope")
    }
}

struct CommunityNewsRoute: View {
    @State private var model: RSSFeedListViewModel
    let playback: PodcastPlaybackController
    let userId: String?
    let canVote: Bool
    let showSignIn: () -> Void

    init(
        client: APIClient,
        playback: PodcastPlaybackController,
        userId: String?,
        canVote: Bool,
        showSignIn: @escaping () -> Void
    ) {
        let model = RSSFeedListViewModel(client: client, contentType: .news)
        model.newsScope = .communities
        _model = State(initialValue: model)
        self.playback = playback
        self.userId = userId
        self.canVote = canVote
        self.showSignIn = showSignIn
    }

    var body: some View {
        RSSFeedListView(
            viewModel: model,
            playbackController: playback,
            isSignedIn: true,
            canVote: canVote,
            currentUserId: userId,
            showSignIn: showSignIn
        )
    }
}
