import SwiftUI
import VouchaDesignSystem
import VouchaLocalization
import VouchaModels

extension StaffModerationReportCard {
    @ViewBuilder
    var judgement: some View {
        let saved = viewModel.savedJudgements[report.id]
        let listed = report.judgement
        if let action = saved?.recommendedAction ?? listed?.recommendedAction,
           let internalResponse = saved?.internalResponse ?? listed?.internalResponse,
           let publicResponse = saved?.publicResponse ?? listed?.publicResponse {
            VStack(alignment: .leading) {
                Text(UiMessages.string(
                    .nativeSwiftModerationReportsAiJudgement,
                    parameters: ["action": action],
                    locale: nativeUiLocale
                ))
                Text(internalResponse)
                if !publicResponse.isEmpty {
                    Text(publicResponse)
                }
                if listed?.isStale == true, saved == nil || saved?.id == listed?.id {
                    Label(
                        UiMessages.string(.nativeSwiftModerationReportsOutdated, locale: nativeUiLocale),
                        systemImage: "clock.badge.exclamationmark"
                    )
                }
            }
        } else {
            Text(UiMessages.string(
                .nativeSwiftModerationReportsAiJudgementUnavailable,
                locale: nativeUiLocale
            )).foregroundStyle(.secondary)
        }
    }

    @ViewBuilder
    var banEvasion: some View {
        if let context = report.communityBanEvasion {
            VStack(alignment: .leading) {
                Label(
                    UiMessages.string(.nativeSwiftModerationReportsBanEvasionSignal, locale: nativeUiLocale),
                    systemImage: "person.crop.circle.badge.exclamationmark"
                )
                Text(UiMessages.string(
                    .nativeSwiftModerationReportsCommunity,
                    parameters: ["community": context.communitySlug],
                    locale: nativeUiLocale
                ))
                Text(UiMessages.string(
                    .nativeSwiftModerationReportsMatchedAccount,
                    parameters: ["account": moderationIdentityLabel(
                        displayName: context.sourceDisplayName,
                        username: context.sourceUsername,
                        isDeleted: context.sourceIsDeleted,
                        locale: nativeUiLocale
                    )],
                    locale: nativeUiLocale
                ))
                Text(UiMessages.string(
                    .nativeSwiftModerationReportsScore,
                    parameters: ["score": UiMessages.percent(context.score, locale: nativeUiLocale)],
                    locale: nativeUiLocale
                ))
            }
        }
    }

    func reportCountText(_ count: Int) -> String {
        UiMessages.string(UiMessage(
            .nativeSwiftModerationReportsReportCount,
            numberParameters: ["count": Double(count)]
        ), locale: nativeUiLocale)
    }
}
