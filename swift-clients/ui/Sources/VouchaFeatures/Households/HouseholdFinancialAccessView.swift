import SwiftUI
import VouchaDesignSystem
import VouchaLocalization

/// The owner sees a member's choice; a member sees their own and can change it.
struct HouseholdFinancialAccessView: View {
    @Environment(\.locale)
    private var nativeUiLocale
    let granted: Bool
    let isOwner: Bool
    let isChanging: Bool
    let change: (Bool) async -> Void

    var body: some View {
        Text(UiMessages.string(statusKey, locale: nativeUiLocale))
            .foregroundStyle(Colors.secondaryLabel)
        if !isOwner {
            Button(UiMessages.string(
                granted ? .settingsHouseholdFinancialAccessRemove : .settingsHouseholdFinancialAccessAllow,
                locale: nativeUiLocale
            )) { Task { await change(!granted) } }
                .disabled(isChanging)
        }
    }

    private var statusKey: UiMessageKey {
        if isOwner {
            return granted
                ? .settingsHouseholdFinancialAccessMemberAllowed
                : .settingsHouseholdFinancialAccessMemberNotAllowed
        }
        return granted
            ? .settingsHouseholdFinancialAccessYouAllowed
            : .settingsHouseholdFinancialAccessYouNotAllowed
    }
}

struct HouseholdFinancialAccessNoticeView: View {
    @Environment(\.locale)
    private var nativeUiLocale
    let notice: HouseholdFinancialAccessNotice

    var body: some View {
        Text(UiMessages.string(notice.message, locale: nativeUiLocale))
            .foregroundStyle(notice.isFailure ? Color.red : Colors.secondaryLabel)
        if let detail = notice.detail {
            Text(UiMessages.string(detail, locale: nativeUiLocale)).foregroundStyle(.red)
        }
    }
}
