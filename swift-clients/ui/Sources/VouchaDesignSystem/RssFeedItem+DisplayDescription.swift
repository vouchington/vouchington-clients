import Foundation
import SwiftSoup
import VouchaModels

public extension RssFeedItem {
    /// `data.description` as a person should read it, or nil when there is nothing to show.
    ///
    /// The API sends plain text, which is shown as it is. A server from before that change sends the
    /// feed's own HTML, so text with real markup in it is reduced to its words.
    var displayDescription: String? {
        guard var text = data?.description else { return nil }
        if text.range(of: Self.feedMarkupPattern, options: [.regularExpression, .caseInsensitive]) != nil {
            text = (try? SwiftSoup.parseBodyFragment(text).body()?.text()) ?? ""
        }
        let trimmed = text.trimmingCharacters(in: .whitespacesAndNewlines)
        return trimmed.isEmpty ? nil : trimmed
    }

    /// A closing tag, a line break, or a link or image tag. A lone `<p>` or `Array<T>` is just text.
    private static var feedMarkupPattern: String {
        #"</(p|div|a|span|strong|em|b|i|ul|ol|li|h[1-6]|blockquote|figure|figcaption"#
            + #"|table|code|pre|article|section)\s*>|<br\s*/?>|<(img|a)\s[^<>]*\b(src|href)\s*="#
    }
}
