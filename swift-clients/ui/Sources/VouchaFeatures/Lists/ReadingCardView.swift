import SwiftUI
import VouchaAPI
import VouchaCore
import VouchaDesignSystem
import VouchaLocalization
import VouchaModels

enum ReadingCardMode: CaseIterable {
    case compact, card, inline

    var title: UiMessageKey {
        switch self {
        case .compact: .extractedFeedFeedViewToggleCompact99452646
        case .card: .extractedFeedFeedViewToggleCardBe3702e3
        case .inline: .sharedNewsReadingViewInline
        }
    }
}

struct ReadingCardPicker: View {
    @Environment(\.locale)
    private var locale
    @Binding var mode: ReadingCardMode

    var body: some View {
        Picker(UiMessages.string(.extractedSharedViewModeDropdownViewDcc839a4, locale: locale), selection: $mode) {
            ForEach(ReadingCardMode.allCases, id: \.self) { choice in
                Text(UiMessages.string(choice.title, locale: locale)).tag(choice)
            }
        }
        .pickerStyle(.segmented)
    }
}

struct ReadingCardView: View {
    @Environment(\.locale)
    private var locale
    let card: ReadingCard
    let mode: ReadingCardMode
    let client: APIClient
    let viewerId: String?
    let hideDownCount: Bool
    let isStaffViewer: Bool
    var fallbackTitle: String?

    var body: some View {
        switch card {
        case .hidden:
            Text(UiMessages.string(.sharedProfileItemUnavailable, locale: locale))
        case let .article(article, election, vote, thumbnail, html):
            let url = VouchaURLResolver.absoluteString(for: thumbnail, relativeTo: client.baseURL)
            VStack(alignment: .leading, spacing: Spacing.sm) {
                if article.title?.isEmpty != false, let fallbackTitle {
                    Text(verbatim: fallbackTitle)
                }
                RssFeedItemCard(
                    item: article.replacingThumbnailURL(url),
                    variant: mode == .compact ? .compact : .expanded,
                    election: election,
                    myVote: vote ?? election?.myVote ?? article.election?.myVote,
                    canCreateVote: false,
                    showsDescription: mode != .inline,
                    apiBaseURL: client.baseURL
                )
                if mode == .inline {
                    NativeHtmlContent(html: html, fallback: article.displayDescription)
                }
            }
        case let .post(source, metrics, election, vote):
            let post = source.hydrated(
                renderedHtml: nil, metrics: metrics, election: election ?? source.election, voteChoice: vote
            )
            PostCard(
                post: post,
                authorName: AccountNamePresentation.cardAuthor(of: post),
                imageConfig: AppConfig(baseURL: client.baseURL, imageBaseURL: client.imageBaseURL),
                variant: mode == .compact ? .compact : .expanded,
                showFullBody: mode == .inline,
                myVote: post.election?.myVote, canCreateVote: false,
                hideDownCount: hideDownCount, currentUserId: viewerId, isStaffViewer: isStaffViewer
            )
        }
    }
}
