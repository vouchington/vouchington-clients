import SwiftUI
import VouchaDesignSystem
import VouchaLocalization
import VouchaModels

struct StaffModerationReportCard: View {
    @Environment(\.locale)
    var nativeUiLocale
    let report: StaffModerationReport
    @Bindable
    var viewModel: ModerationReportsViewModel
    let onNavigate: (String) -> Void
    let onConfirm: (ModerationReportsConfirmation) -> Void
    @State
    private var warningPresented = false

    var body: some View {
        GroupBox {
            VStack(alignment: .leading, spacing: Spacing.sm) {
                HStack(alignment: .top) {
                    Button {
                        viewModel.toggleSelection(report.id)
                    } label: {
                        Image(systemName: viewModel.selectedReportIds.contains(report.id)
                            ? "checkmark.square.fill" : "square")
                    }
                    .buttonStyle(.plain)
                    .disabled(viewModel.isQueueActionInProgress || viewModel.inFlightReportIds.contains(report.id))
                    reportHeader(
                        label: report.targetLabel,
                        status: report.status,
                        path: report.targetPath,
                        locale: nativeUiLocale,
                        onNavigate: onNavigate
                    )
                }
                Text(UiMessages.string(
                    .nativeSwiftModerationReportsReportSummary,
                    parameters: [
                        "reports": reportCountText(report.reportCount),
                        "reason": report.reason,
                        "date": UiMessages.abbreviatedDateTime(
                            report.createdAt,
                            locale: nativeUiLocale
                        )
                    ],
                    locale: nativeUiLocale
                ))
                if let content = report.targetContent,
                   let text = NormalizedAuthoredText(
                       text: content.text,
                       declaredLanguage: content.declaredLanguage,
                       detectedLanguage: content.linguaRsDetectedLanguage
                   ) {
                    Text(text.value)
                        .font(Typography.subheadline)
                        .authoredContentLanguage(
                            declared: text.declaredLanguage,
                            detected: text.detectedLanguage
                        )
                }
                ReportExcerpt(
                    content: report.targetContent,
                    path: report.targetAvailable == false ? nil : report.targetPath,
                    onNavigate: onNavigate
                )
                Text(UiMessages.string(
                    .nativeSwiftModerationReportsReporter,
                    parameters: ["reporter": moderationIdentityLabel(
                        displayName: report.reporterDisplayName,
                        username: report.reporterUsername,
                        isDeleted: report.reporterIsDeleted,
                        locale: nativeUiLocale
                    )],
                    locale: nativeUiLocale
                ))
                if report.reviewedAt != nil {
                    LabeledContent(
                        UiMessages.string(.nativeSwiftIntegrityResolvedBy, locale: nativeUiLocale),
                        value: moderationIdentityLabel(
                            displayName: report.resolverDisplayName,
                            username: report.resolverUsername,
                            isDeleted: report.resolverIsDeleted,
                            locale: nativeUiLocale
                        )
                    )
                }
                if let text = report.reportedNote {
                    ReportedNoteText(text: text)
                }
                if let note = report.note {
                    Text(UiMessages.string(
                        .nativeSwiftModerationReportsNote,
                        parameters: ["note": note],
                        locale: nativeUiLocale
                    ))
                }
                if let context = report.postModerationContext {
                    Text(UiMessages.string(
                        .nativeSwiftModerationReportsModerationContext,
                        parameters: ["context": String(describing: context)],
                        locale: nativeUiLocale
                    ))
                }
                if report.entityType == "user", viewModel.viewerTier.isStaff, viewModel.client != nil {
                    Button(UiMessages.string(
                        .extractedModerationUserModNotesCellViewModeratorNotesC7c79aa4, locale: nativeUiLocale
                    )) {
                        viewModel.showRecords(.notes(userId: report.entityId))
                    }
                }
                judgement
                banEvasion
                if let error = viewModel.actionErrors[report.id] {
                    Label(UiMessages.string(error, locale: nativeUiLocale), systemImage: "exclamationmark.triangle")
                        .foregroundStyle(Colors.negativeVote)
                }
                ModerationReportActionButtons(
                    report: report,
                    viewModel: viewModel,
                    onWarning: { warningPresented = true },
                    onConfirm: onConfirm
                )
            }
            .font(Typography.caption)
            .frame(maxWidth: .infinity, alignment: .leading)
        }
        .sheet(isPresented: $warningPresented) {
            ModerationReportWarningDialog(
                reportId: report.id,
                viewModel: viewModel,
                isPresented: $warningPresented
            )
        }
    }

}

func reportHeader(
    label: String,
    status: ModerationReportStatus,
    path: String?,
    locale: Locale,
    onNavigate: @escaping (String) -> Void
) -> some View {
    HStack {
        if let path {
            Button(label) { onNavigate(path) }
                .buttonStyle(.plain)
                .foregroundStyle(.tint)
        } else {
            Text(label).font(Typography.headline)
        }
        Spacer()
        Text(UiMessages.string(status.titleKey, locale: locale)).foregroundStyle(.secondary)
    }
}
