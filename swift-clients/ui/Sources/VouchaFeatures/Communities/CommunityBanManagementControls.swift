import SwiftUI
import VouchaLocalization
import VouchaModels

struct CommunityBanManagementControls: View {
    @Environment(\.locale) var nativeUiLocale
    @Bindable var viewModel: CommunityDetailViewModel
    @State private var showsLiftAllConfirmation = false

    var body: some View {
        VStack(alignment: .leading) {
            Button(UiMessages.string(.nativeSwiftCommunitiesBans, locale: nativeUiLocale)) {
                Task { await viewModel.loadBanHistory() }
            }
            banRows(viewModel.banHistory)
            if viewModel.banHistoryCursor != nil {
                Button(UiMessages.string(.nativeSwiftCommonLoadMore, locale: nativeUiLocale)) {
                    Task { await viewModel.loadBanHistory(more: true) }
                }
            }
            TextField(
                UiMessages.string(.nativeSwiftCommunitiesUserId, locale: nativeUiLocale),
                text: $viewModel.banLookupUserId
            )
            Button(UiMessages.string(UiMessageKey.moderationCommunityBansActive, locale: nativeUiLocale)) {
                Task { await viewModel.loadActiveBans(userId: viewModel.banLookupUserId) }
            }
            banRows(viewModel.activeBans)
            if viewModel.activeBansCursor != nil {
                Button(UiMessages.string(.nativeSwiftCommonLoadMore, locale: nativeUiLocale)) {
                    Task { await viewModel.loadActiveBans(userId: viewModel.activeBansUserId, more: true) }
                }
            }
            if viewModel.hasActiveBan(userId: viewModel.activeBansUserId) {
                Button(
                    UiMessages.string(UiMessageKey.moderationCommunityBansLiftAll, locale: nativeUiLocale),
                    role: .destructive
                ) {
                    showsLiftAllConfirmation = viewModel.requestLiftAllBans(userId: viewModel.activeBansUserId)
                }
            }
            if let detail = viewModel.banDetail {
                Text(verbatim: detail.reason ?? "")
            }
            if let error = viewModel.banError {
                Text(verbatim: UiMessages.string(error, locale: nativeUiLocale)).foregroundStyle(.red)
            }
        }
        .disabled(viewModel.isLoadingBans || viewModel.isLiftingBans)
        .confirmationDialog(
            UiMessages.string(UiMessageKey.moderationCommunityBansConfirmLiftAll, locale: nativeUiLocale),
            isPresented: $showsLiftAllConfirmation
        ) {
            Button(
                UiMessages.string(UiMessageKey.moderationCommunityBansLiftAll, locale: nativeUiLocale),
                role: .destructive
            ) {
                Task { await viewModel.confirmLiftAllBans() }
            }
        } message: {
            Text(verbatim: UiMessages.string(
                UiMessageKey.moderationCommunityBansConfirmLiftAllDescription,
                parameters: ["userLabel": viewModel.pendingLiftAllUserId.map {
                    UiMessages.string(viewModel.liftAllAccountLabel($0), locale: nativeUiLocale)
                } ?? ""], locale: nativeUiLocale
            ))
        }
    }

    private func banRows(_ rows: [CommunityBan]) -> some View {
        ForEach(rows) { ban in
            HStack {
                Button {
                    Task { await viewModel.loadBanDetail(banId: ban.id) }
                } label: {
                    Text(verbatim: ban.id)
                }
                // Naming the account fills the user ID field, so the ID is never shown as a name.
                Button {
                    viewModel.banLookupUserId = ban.userId
                } label: {
                    Text(verbatim: UiMessages.string(viewModel.banUserLabel(ban.userId), locale: nativeUiLocale))
                }
                Text(verbatim: UiMessages.string(viewModel.banState(ban).titleKey, locale: nativeUiLocale))
                if viewModel.banState(ban) == .active {
                    Button(UiMessages.string(.nativeSwiftCommunityActionsLiftBan, locale: nativeUiLocale)) {
                        Task { await viewModel.liftBan(banId: ban.id) }
                    }
                }
            }
        }
    }
}
