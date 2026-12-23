import SwiftUI
import VouchaDesignSystem
import VouchaLocalization
import VouchaModels

extension FollowerDistributionSendSheet {
    func recipientToggle(_ recipient: PublicUser) -> some View {
        let displayName = UiMessages.string(
            AccountNamePresentation.label(recipient.displayAccount?.name, recipient.name, recipient.username),
            locale: nativeUiLocale
        )
        let imageURL = recipient.profileImagePlacement.flatMap { placement in
            imageConfig.imageURL(
                forPlacementId: placement.placementId,
                revision: placement.placementRevision,
                imageId: placement.imageId,
                width: 96
            )
        }

        return Toggle(
            isOn: Binding(
                get: { viewModel.selectedRecipientIds.contains(recipient.id) },
                set: { _ in viewModel.toggleRecipient(recipient.id) }
            )
        ) {
            HStack(spacing: Spacing.sm) {
                Avatar(imageURL: imageURL, username: displayName, size: 36)
                    .accessibilityHidden(true)
                VStack(alignment: .leading) {
                    Text(verbatim: displayName)
                    if let username = recipient.username?.trimmedOrNil {
                        Text(verbatim: UiMessages.string(.userContent("@\(username)"), locale: nativeUiLocale))
                            .font(Typography.caption)
                            .foregroundStyle(Colors.secondaryLabel)
                    }
                }
            }
        }
    }
}
