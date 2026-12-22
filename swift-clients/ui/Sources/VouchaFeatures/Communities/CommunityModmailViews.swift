import SwiftUI
import VouchaDesignSystem
import VouchaLocalization

struct CommunityModmailThreadCard: View {
    @Environment(\.locale)
    private var nativeUiLocale
    let entry: CommunityModmailInboxEntry
    let onNavigate: (String) -> Void

    var body: some View {
        GroupBox {
            VStack(alignment: .leading, spacing: Spacing.sm) {
                CommunityModmailPersonView(label: entry.subject, onNavigate: onNavigate)
                    .font(Typography.headline)
                HStack(alignment: .firstTextBaseline, spacing: Spacing.xs) {
                    Text(UiMessages.string(entry.status, locale: nativeUiLocale))
                    if let assignee = entry.assignee {
                        CommunityModmailPersonView(label: assignee, onNavigate: onNavigate)
                    }
                }
                .font(Typography.caption)
                Button(UiMessages.string(entry.threadTitle, locale: nativeUiLocale)) {
                    onNavigate(entry.threadPath)
                }
                .accessibilityLabel(Text(verbatim: UiMessages.string(
                    entry.threadDescription,
                    locale: nativeUiLocale
                )))
            }
            .frame(maxWidth: .infinity, alignment: .leading)
        }
    }
}

struct CommunityModmailHeaderView: View {
    let header: CommunityModmailHeader
    let onNavigate: (String) -> Void

    var body: some View {
        VStack(alignment: .leading, spacing: Spacing.xs) {
            CommunityModmailPersonView(label: header.subject, onNavigate: onNavigate)
                .font(Typography.headline)
            if let assignee = header.assignee {
                CommunityModmailPersonView(label: assignee, onNavigate: onNavigate)
                    .font(Typography.subheadline)
            }
        }
    }
}

struct CommunityModmailPersonView: View {
    @Environment(\.locale)
    private var nativeUiLocale
    let label: CommunityModmailPersonLabel
    let onNavigate: (String) -> Void

    var body: some View {
        let text = UiMessages.string(label.text, locale: nativeUiLocale)
        if let path = label.profilePath {
            Button(text) { onNavigate(path) }
                .buttonStyle(.borderless)
        } else {
            Text(verbatim: text)
        }
    }
}
