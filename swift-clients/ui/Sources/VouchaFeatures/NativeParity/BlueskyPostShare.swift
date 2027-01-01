import SwiftUI
import VouchaLocalization
import VouchaModels

struct BlueskyPostShare: View {
    let post: Post
    let baseURL: URL
    let enabled: Bool
    let isSignedIn: Bool
    let underReview: Bool
    @Environment(\.locale) private var locale

    var body: some View {
        if let destination {
            Link(
                UiMessages.string(.extractedPostsShareOnBlueskyMenuItemShareOnBluesky, locale: locale),
                destination: destination
            )
        }
    }

    var destination: URL? {
        guard enabled, isSignedIn, !underReview, post.privacy == .public, post.broadcast == .everyone,
              post.clearanceStatus == .approved,
              post.deletedAt == nil, post.placeholderState == nil,
              let path = NativeBookmarkRow.postPath(type: post.postType, id: post.id, slug: post.slug),
              let origin = URLComponents(url: baseURL, resolvingAgainstBaseURL: false),
              origin.scheme == "https", let host = origin.host else { return nil }
        var page = URLComponents()
        page.scheme = "https"
        page.host = host
        page.port = origin.port
        page.path = path
        guard let url = page.url?.absoluteString, url.count <= 300 else { return nil }
        let title = post.title ?? ""
        let budget = 300 - url.count - 2
        let text: String
        if title.isEmpty || budget < 1 {
            text = url
        } else {
            let excerpt = title.count > budget ? String(title.prefix(budget - 1)) + "…" : title
            text = excerpt + "\n\n" + url
        }
        var compose = URLComponents()
        compose.scheme = "https"
        compose.host = "bsky.app"
        compose.path = "/intent/compose"
        compose.queryItems = [URLQueryItem(name: "text", value: text)]
        compose.percentEncodedQuery = compose.percentEncodedQuery?.replacingOccurrences(of: "+", with: "%2B")
        return compose.url
    }
}
