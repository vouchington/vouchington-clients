import SwiftUI
import VouchaAuth
import VouchaDesignSystem
import VouchaLocalization

/// Tells site staff why their staff tools are missing: the API leaves the role out of a session
/// that has no verified second factor. The app shell shows it once, above every screen.
public struct StaffMfaBanner: View {
    public static let settingsTargetPath = "/my/identity"

    @Environment(\.locale)
    private var locale

    private let sessionManager: SessionManager
    private let navigate: @MainActor (String) -> Void

    public init(sessionManager: SessionManager, navigate: @escaping @MainActor (String) -> Void) {
        self.sessionManager = sessionManager
        self.navigate = navigate
    }

    public var body: some View {
        if sessionManager.staffMfaRequired {
            HStack(alignment: .top, spacing: Spacing.sm) {
                Image(systemName: "exclamationmark.shield")
                    .accessibilityHidden(true)
                VStack(alignment: .leading, spacing: Spacing.xs) {
                    Text(UiMessages.string(.sharedStaffMfaBannerTitle, locale: locale))
                        .font(.headline)
                        .accessibilityAddTraits(.isHeader)
                    Text(UiMessages.string(.sharedStaffMfaBannerBody, locale: locale))
                        .font(.subheadline)
                    Button(UiMessages.string(.sharedStaffMfaBannerLink, locale: locale)) {
                        navigate(Self.settingsTargetPath)
                    }
                    .buttonStyle(.bordered)
                }
                .fixedSize(horizontal: false, vertical: true)
                Spacer(minLength: 0)
            }
            .padding(Spacing.md)
            .background(Color.secondary.opacity(0.12))
            .accessibilityElement(children: .contain)
        }
    }
}
