import SwiftUI
import VouchaDesignSystem
import VouchaLocalization
import VouchaModels

/// The posts a simulation would flag. It is shown only for a run that answered.
struct CommunityAutomodSimulationPosts: View {
    let posts: [CommunityAutomodSimulationResult]
    @Environment(\.locale)
    private var locale

    var body: some View {
        if posts.isEmpty {
            Text(UiMessages.string(
                .extractedCommunitiesCommunityAgentPromptTestPanelNoProjectedMatches713caf31,
                locale: locale
            ))
        } else {
            ForEach(posts, id: \.postId) { post in
                VStack(alignment: .leading, spacing: 2) {
                    if !post.title.isEmpty {
                        Text(verbatim: post.title).bold()
                    }
                    if !post.contentExcerpt.isEmpty {
                        Text(verbatim: post.contentExcerpt).lineLimit(2)
                    }
                }
                .authoredContentLanguage(declared: post.declaredLanguage, detected: post.linguaRsDetectedLanguage)
            }
        }
    }
}
