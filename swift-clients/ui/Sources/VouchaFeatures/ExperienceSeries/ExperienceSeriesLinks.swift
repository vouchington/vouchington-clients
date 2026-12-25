import SwiftUI
import VouchaDesignSystem
import VouchaLocalization
import VouchaModels

extension ExperienceSeriesMember {
    func titleText(untitled: UiMessageKey) -> UiVerbatimText {
        title.isEmpty ? .message(untitled) : .userContent(title)
    }
}

/// A headed list of series members. The server sends no authors, so none are named.
struct ExperienceSeriesLinks: View {
    @Environment(\.locale)
    private var nativeUiLocale
    let label: UiMessageKey
    let members: [ExperienceSeriesMember]
    var currentPostId: String?
    var untitled: UiMessageKey = .sharedExperienceSeriesUntitled
    let onNavigate: (String) -> Void

    var body: some View {
        if !members.isEmpty {
            VStack(alignment: .leading, spacing: Spacing.xs) {
                Text(UiMessages.string(label, locale: nativeUiLocale))
                    .font(Typography.subheadline.weight(.semibold))
                    .accessibilityAddTraits(.isHeader)
                ForEach(members) { member in
                    if member.id == currentPostId {
                        title(member, isLink: false)
                            .accessibilityAddTraits(.isSelected)
                    } else {
                        Button { onNavigate(member.path) } label: { title(member, isLink: true) }
                            .buttonStyle(.plain)
                            .accessibilityAddTraits(.isLink)
                    }
                }
            }
            .frame(maxWidth: .infinity, alignment: .leading)
            .accessibilityElement(children: .contain)
        }
    }

    private func title(_ member: ExperienceSeriesMember, isLink: Bool) -> some View {
        Text(verbatim: UiMessages.string(member.titleText(untitled: untitled), locale: nativeUiLocale))
            .underline(isLink)
            .authoredContentLanguage(declared: member.declaredLanguage, detected: member.linguaRsDetectedLanguage)
    }
}

/// "Latest in this series" under a post card, only while the card shows the post's content.
struct ExperienceSeriesLatestLinks: View {
    let post: Post
    let viewerId: String?
    let isStaffViewer: Bool
    let onNavigate: (String) -> Void

    var body: some View {
        switch post.contentPresentation(viewerId: viewerId, isStaffViewer: isStaffViewer) {
        case .content, .underReviewForStaff:
            ExperienceSeriesLinks(
                label: .sharedExperienceSeriesLatest, members: post.experienceSeriesLatest,
                currentPostId: post.id, onNavigate: onNavigate
            )
        case .removedForAuthor, .unavailable:
            EmptyView()
        }
    }
}
