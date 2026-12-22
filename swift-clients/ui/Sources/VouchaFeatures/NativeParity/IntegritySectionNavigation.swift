import SwiftUI
import VouchaDesignSystem
import VouchaLocalization

struct IntegritySectionNavigation: View {
    @Environment(\.locale)
    private var nativeUiLocale
    let selectedPenalties: Bool
    let onNavigate: (String) -> Void

    var body: some View {
        HStack(spacing: Spacing.sm) {
            Button(text(.nativeSwiftIntegrityFlags)) { onNavigate(IntegrityRouteKind.reportFlags.rawValue) }
                .disabled(!selectedPenalties)
            Button(text(.nativeSwiftIntegrityPenalties)) { onNavigate(IntegrityRouteKind.reportPenalties.rawValue) }
                .disabled(selectedPenalties)
        }
    }

    private func text(_ key: UiMessageKey) -> String {
        UiMessages.string(key, locale: nativeUiLocale)
    }
}
