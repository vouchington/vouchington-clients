import SwiftUI
import VouchaDesignSystem
import VouchaLocalization
import VouchaModels

struct CommunityRestrictionControls: View {
    @Environment(\.locale)
    var nativeUiLocale
    @Bindable
    var viewModel: CommunityDetailViewModel
    let isSignedIn: Bool
    let showSignIn: () -> Void

    @State
    private var restrictionId = ""
    @State
    private var restrictionTypes = "require_post_approval"
    @State
    private var restrictionReason = ""

    var body: some View {
        VStack(alignment: .leading, spacing: Spacing.xs) {
            Text(UiMessages.string(.nativeSwiftCommunitiesRestrictions, locale: nativeUiLocale))
                .font(Typography.subheadline)
            TextField(
                UiMessages.string(.nativeSwiftCommunitiesRestrictionTypes, locale: nativeUiLocale),
                text: $restrictionTypes
            ).textFieldStyle(.roundedBorder)
            if viewModel.canLiftRestrictions {
                TextField(
                    UiMessages.string(.nativeSwiftCommunitiesRestrictionId, locale: nativeUiLocale),
                    text: $restrictionId
                ).textFieldStyle(.roundedBorder)
            }
            TextField(
                UiMessages.string(.nativeSwiftCommunitiesReason, locale: nativeUiLocale),
                text: $restrictionReason
            ).textFieldStyle(.roundedBorder)
            HStack {
                actionButton(.nativeSwiftCommunityActionsActivate, systemImage: "lock") {
                    Task {
                        await viewModel.activateRestrictions(
                            restrictionTypes: parsedRestrictionTypes(),
                            reason: restrictionReason
                        )
                    }
                }
                if viewModel.canLiftRestrictions {
                    actionButton(.nativeSwiftCommunityActionsLift, systemImage: "lock.open") {
                        Task { await viewModel.liftRestriction(restrictionId: restrictionId) }
                    }
                }
            }
        }
    }

    private func actionButton(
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

    private func parsedRestrictionTypes() -> [CommunityRestrictionType] {
        restrictionTypes
            .split(separator: ",")
            .compactMap { token in
                CommunityRestrictionType(rawValue: token.trimmingCharacters(in: .whitespacesAndNewlines))
            }
    }
}
