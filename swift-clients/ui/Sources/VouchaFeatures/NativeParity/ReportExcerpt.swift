import SwiftUI
import VouchaDesignSystem
import VouchaLocalization
import VouchaModels

struct ReportExcerpt: View {
    @Environment(\.locale)
    private var locale
    let content: AuthoredContentText?
    let path: String?
    let onNavigate: (String) -> Void

    var body: some View {
        if let preview = content?.preview, !preview.text.isEmpty {
            Text(verbatim: preview.text)
                .authoredContentLanguage(
                    declared: preview.declaredLanguage,
                    detected: preview.linguaRsDetectedLanguage
                )
            if preview.truncated, let path, !path.isEmpty {
                Button(UiMessages.string(.nativeSwiftIntegrityOpenTarget, locale: locale)) {
                    onNavigate(path)
                }
            }
        }
    }
}

struct ReportedNoteText: View {
    @Environment(\.locale)
    private var locale
    let text: String

    var body: some View {
        if !text.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty {
            Text(verbatim: UiMessages.string(.sharedReportedNoteLabel, locale: locale))
            Text(verbatim: text)
        }
    }
}

struct CommunityPendingReportCard: View {
    @Environment(\.locale)
    private var locale
    let report: CommunityPendingReport
    var isStaff = false
    let onNavigate: (String) -> Void

    var body: some View {
        VStack(alignment: .leading, spacing: Spacing.sm) {
            Text(verbatim: report.targetLabel).font(Typography.headline)
            Text(verbatim: report.reason)
            if isStaff {
                staffIdentities
                if let text = report.reportedNote {
                    ReportedNoteText(text: text)
                }
            }
            if let content = report.targetContent, !content.text.isEmpty, content.text != report.targetLabel {
                Text(verbatim: content.text)
                    .authoredContentLanguage(
                        declared: content.declaredLanguage,
                        detected: content.linguaRsDetectedLanguage
                    )
            }
            ReportExcerpt(
                content: report.targetContent,
                path: report.targetAvailable == false ? nil : report.targetPath,
                onNavigate: onNavigate
            )
        }
    }

    @ViewBuilder private var staffIdentities: some View {
        if let deleted = report.reporterIsDeleted {
            Text(verbatim: UiMessages.string(
                .nativeSwiftModerationReportsReporter,
                parameters: ["reporter": moderationIdentityLabel(
                    displayName: report.reporterDisplayName, username: report.reporterUsername,
                    isDeleted: deleted, locale: locale
                )],
                locale: locale
            ))
        }
        if let deleted = report.resolverIsDeleted {
            LabeledContent(
                UiMessages.string(.nativeSwiftIntegrityResolvedBy, locale: locale),
                value: moderationIdentityLabel(
                    displayName: report.resolverDisplayName, username: report.resolverUsername,
                    isDeleted: deleted, locale: locale
                )
            )
        }
        if let context = report.communityBanEvasion, let deleted = context.sourceIsDeleted {
            Text(verbatim: UiMessages.string(
                .nativeSwiftModerationReportsMatchedAccount,
                parameters: ["account": moderationIdentityLabel(
                    displayName: context.sourceDisplayName, username: context.sourceUsername,
                    isDeleted: deleted, locale: locale
                )],
                locale: locale
            ))
        }
    }
}
