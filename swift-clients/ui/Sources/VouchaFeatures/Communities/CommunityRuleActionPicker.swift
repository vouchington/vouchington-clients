import SwiftUI
import VouchaDesignSystem
import VouchaLocalization
import VouchaModels

/// Chooses what a rule's flag does. An action this build does not know stays listed under its raw value.
struct CommunityRuleActionPicker: View {
    @Environment(\.locale)
    private var locale
    @Binding var action: CommunityAutomodActionSetting
    let identifier: String

    var body: some View {
        VStack(alignment: .leading, spacing: Spacing.xs) {
            Picker(
                UiMessages.string(.extractedCommunitiesCommunityAutomodActionFormAutomodAction83211784, locale: locale),
                selection: $action
            ) {
                ForEach(options, id: \.self) { option in
                    Text(verbatim: UiMessages.string(option.nativeTitle, locale: locale)).tag(option)
                }
            }
            .accessibilityIdentifier(identifier)
            if let description = action.nativeDescriptionKey {
                Text(UiMessages.string(description, locale: locale))
                    .foregroundStyle(.secondary)
            }
        }
    }

    private var options: [CommunityAutomodActionSetting] {
        CommunityAutomodActionSetting.selectable + (action.isSelectable ? [] : [action])
    }
}

extension CommunityAutomodActionSetting {
    var nativeTitle: UiVerbatimText {
        switch self {
        case .recordOnly: .message(.extractedCommunitiesCommunityAutomodActionFormRecordOnlyC9184072)
        case .approve: .message(.extractedCommunitiesCommunityAutomodActionFormApprove6a1d9f04)
        case .hold: .message(.extractedCommunitiesCommunityAutomodActionFormHold8b0f2c41)
        case .unpublish: .message(.extractedCommunitiesCommunityAutomodActionFormUnpublish2db04a54)
        default: .protocolValue(rawValue)
        }
    }

    var nativeDescriptionKey: UiMessageKey? {
        switch self {
        case .recordOnly: .extractedCommunitiesCommunityAutomodActionFormKeepThePostPublishedTheFlagAppears01b0cba0
        case .approve: .extractedCommunitiesCommunityAutomodActionFormApproveApostThatIsWaitingForB83c5e17
        case .hold: .extractedCommunitiesCommunityAutomodActionFormHideThePostUntilAmoderatorApproves4d7a9e12
        case .unpublish: .extractedCommunitiesCommunityAutomodActionFormRemoveThePostFromTheCommunityRight215c4ec5
        default: nil
        }
    }
}
