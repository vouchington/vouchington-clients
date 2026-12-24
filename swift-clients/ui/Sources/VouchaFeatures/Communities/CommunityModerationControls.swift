import SwiftUI
import VouchaAPI
import VouchaDesignSystem
import VouchaLocalization

struct CommunityModerationAdminControls: View {
    @Environment(\.locale)
    var nativeUiLocale
    @Bindable
    var viewModel: CommunityDetailViewModel
    let isSignedIn: Bool
    let showSignIn: () -> Void

    @State
    private var reportId = ""
    @State
    private var moderationReason = ""
    @State
    private var warningUserId = ""
    @State
    private var warningPublicMessage = ""
    @State
    private var banUserId = ""
    @State
    private var banReason = ""
}

extension CommunityModerationAdminControls {
    private var warningTarget: WarningTarget? {
        WarningTarget(userId: warningUserId, reportId: reportId)
    }

    var body: some View {
        VStack(alignment: .leading, spacing: Spacing.sm) {
            Text(UiMessages.string(.nativeSwiftCommunitiesModeration, locale: nativeUiLocale)).font(Typography.headline)

            VStack(alignment: .leading, spacing: Spacing.xs) {
                Text(UiMessages.string(.nativeSwiftCommunitiesPostReview, locale: nativeUiLocale))
                    .font(Typography.subheadline)
                TextField(
                    UiMessages.string(.nativeSwiftCommunitiesPostId, locale: nativeUiLocale),
                    text: $viewModel.moderationQueryPostId
                )
                .textFieldStyle(.roundedBorder)
                moderationButton(.nativeModerationSummaryTitle, systemImage: "checkmark.shield") {
                    Task { await viewModel.loadModerationResults(postId: viewModel.moderationQueryPostId) }
                }
                ForEach(viewModel.moderationResults) { row in
                    NativeSurfaceRow(row: row)
                }
                if let error = viewModel.moderationResultsError {
                    Text(verbatim: UiMessages.string(error, locale: nativeUiLocale))
                        .foregroundStyle(.red)
                }
                HStack {
                    moderationButton(.nativeSwiftCommunityActionsUnpublish, systemImage: "eye.slash") {
                        Task { await viewModel.unpublishPendingPost(postId: viewModel.moderationQueryPostId) }
                    }
                    moderationButton(.nativeSwiftCommunityActionsClaim, systemImage: "hand.raised") {
                        Task { await viewModel.claimPendingPost(postId: viewModel.moderationQueryPostId) }
                    }
                    moderationButton(.nativeSwiftCommunityActionsRelease, systemImage: "hand.thumbsdown") {
                        Task { await viewModel.releasePendingPost(postId: viewModel.moderationQueryPostId) }
                    }
                    moderationButton(.nativeSwiftCommunityActionsEscalate, systemImage: "arrow.up.circle") {
                        Task { await viewModel.escalatePendingPost(postId: viewModel.moderationQueryPostId) }
                    }
                }
            }

            VStack(alignment: .leading, spacing: Spacing.xs) {
                Text(UiMessages.string(.nativeSwiftCommunitiesReportReview, locale: nativeUiLocale))
                    .font(Typography.subheadline)
                TextField(UiMessages.string(.nativeSwiftCommunitiesReportId, locale: nativeUiLocale), text: $reportId)
                    .textFieldStyle(.roundedBorder)
                TextField(
                    UiMessages.string(.nativeSwiftCommunitiesUserId, locale: nativeUiLocale),
                    text: $warningUserId
                ).textFieldStyle(.roundedBorder)
                TextField(
                    UiMessages.string(.nativeSwiftCommunitiesWarningReason, locale: nativeUiLocale),
                    text: $moderationReason
                ).textFieldStyle(.roundedBorder)
                TextField(
                    UiMessages.string(.nativeSwiftCommunitiesPublicMessage, locale: nativeUiLocale),
                    text: $warningPublicMessage
                ).textFieldStyle(.roundedBorder)
                HStack {
                    moderationButton(.nativeSwiftCommunityActionsWarn, systemImage: "exclamationmark.triangle") {
                        guard let warningTarget else { return }
                        Task {
                            await viewModel.issueCommunityWarning(
                                target: warningTarget,
                                reason: moderationReason,
                                publicMessage: warningPublicMessage,
                                resolveReport: true
                            )
                        }
                    }
                    .disabled(isSignedIn && warningTarget == nil)
                    moderationButton(.nativeSwiftCommunityActionsClaim, systemImage: "hand.raised") {
                        Task { await viewModel.claimModerationReport(reportId: reportId) }
                    }
                    moderationButton(.nativeSwiftCommunityActionsRelease, systemImage: "hand.thumbsdown") {
                        Task { await viewModel.releaseModerationReport(reportId: reportId) }
                    }
                    moderationButton(.nativeSwiftCommunityActionsEscalate, systemImage: "arrow.up.circle") {
                        Task { await viewModel.escalateModerationReport(reportId: reportId) }
                    }
                }
            }

            VStack(alignment: .leading, spacing: Spacing.xs) {
                Text(UiMessages.string(.nativeSwiftCommunitiesBans, locale: nativeUiLocale))
                    .font(Typography.subheadline)
                TextField(UiMessages.string(.nativeSwiftCommunitiesUserId, locale: nativeUiLocale), text: $banUserId)
                    .textFieldStyle(.roundedBorder)
                TextField(UiMessages.string(.nativeSwiftCommunitiesReason, locale: nativeUiLocale), text: $banReason)
                    .textFieldStyle(.roundedBorder)
                HStack {
                    moderationButton(.nativeSwiftCommunityActionsBan, systemImage: "nosign") {
                        Task { await viewModel.banMember(userId: banUserId, reason: banReason, expiresAt: nil) }
                    }

                }
            }

            CommunityBanManagementControls(viewModel: viewModel).disabled(!isSignedIn)

            CommunityRestrictionControls(viewModel: viewModel, isSignedIn: isSignedIn, showSignIn: showSignIn)
        }
    }

    private func moderationButton(
        _ title: UiMessageKey,
        systemImage: String,
        action: @escaping () -> Void
    ) -> some View {
        Button(UiMessages.string(title, locale: nativeUiLocale), systemImage: systemImage) {
            guard isSignedIn else {
                showSignIn()
                return
            }
            action()
        }
    }
}
