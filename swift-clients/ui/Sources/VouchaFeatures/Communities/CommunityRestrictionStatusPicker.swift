import SwiftUI
import VouchaDesignSystem
import VouchaLocalization
import VouchaModels

/// The Active and Past tabs of the restrictions list, with the empty Past text.
struct CommunityRestrictionStatusPicker: View {
    @Environment(\.locale)
    var nativeUiLocale
    let viewModel: CommunityDetailViewModel

    var body: some View {
        VStack(alignment: .leading, spacing: Spacing.sm) {
            Picker(
                UiMessages.string(.nativeSwiftCommunitiesRestrictions, locale: nativeUiLocale),
                selection: Binding(
                    get: { viewModel.restrictionStatus },
                    set: { status in Task { await viewModel.selectRestrictionStatus(status) } }
                )
            ) {
                Text(UiMessages.string(UiMessageKey.moderationRestrictionsActive, locale: nativeUiLocale))
                    .tag(CommunityRestrictionStatus.active)
                Text(UiMessages.string(UiMessageKey.moderationRestrictionsPast, locale: nativeUiLocale))
                    .tag(CommunityRestrictionStatus.past)
            }
            .pickerStyle(.segmented)

            if viewModel.showsNoPastRestrictions {
                Text(UiMessages.string(UiMessageKey.moderationRestrictionsNoPast, locale: nativeUiLocale))
                    .foregroundStyle(.secondary)
            }
        }
    }
}
