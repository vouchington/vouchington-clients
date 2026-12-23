import SwiftUI
import VouchaLocalization
import VouchaModels

/// A single-row representation of a public user: avatar, username, and bio snippet.
public struct UserRow: View {
    public let user: PublicUser
    public let avatarURL: String?

    @Environment(\.locale)
    private var nativeUiLocale

    private var displayName: String {
        user.displayAccount?.name ?? user.verifiedDisplayName ?? user.username
            ?? UiMessages.string(.sharedUserDeletedUser, locale: nativeUiLocale)
    }

    public init(user: PublicUser, avatarURL: String?) {
        self.user = user
        self.avatarURL = avatarURL
    }

    public var body: some View {
        HStack(alignment: .top, spacing: Spacing.sm) {
            Avatar(imageURL: avatarURL, username: displayName)
            VStack(alignment: .leading, spacing: Spacing.xs) {
                Text(verbatim: displayName)
                    .font(Typography.subheadline)
                    .fontWeight(.semibold)
                    .foregroundStyle(.primary)
                AccountTypeBadge(accountType: user.accountType)
                if let markdown = user.markdown, !markdown.isEmpty {
                    NativeHtmlContent(
                        html: nil,
                        fallback: markdown,
                        lineLimit: 2,
                        font: Typography.body,
                        foregroundStyle: .secondary
                    )
                }
            }
            Spacer()
        }
        .padding(.vertical, Spacing.xs)
    }
}
