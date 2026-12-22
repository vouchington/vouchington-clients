import Foundation
import Observation

@Observable
@MainActor
public final class UiLocaleController {
    public private(set) var locale: UiLocale
    public private(set) var overlayGeneration = 0
    private var savedUiLocale: String?
    private let preferredLanguages: [String]

    public init(
        savedUiLocale: String? = nil,
        preferredLanguages: [String] = Locale.preferredLanguages
    ) {
        self.savedUiLocale = savedUiLocale
        self.preferredLanguages = preferredLanguages
        locale = UiLocaleResolver.resolve(
            savedUiLocale: savedUiLocale,
            preferredLanguages: preferredLanguages
        )
    }

    public func update(savedUiLocale: String?) {
        self.savedUiLocale = savedUiLocale
        updateResolvedLocale()
    }

    private func updateResolvedLocale() {
        let resolvedLocale = UiLocaleResolver.resolve(
            savedUiLocale: savedUiLocale,
            preferredLanguages: preferredLanguages
        )
        guard locale != resolvedLocale else { return }
        locale = resolvedLocale
    }

    public func noteOverlayRefresh() {
        overlayGeneration += 1
    }

    public func string(_ key: UiMessageKey, parameters: [String: String] = [:]) -> String {
        string(UiMessage(key, parameters: parameters))
    }

    public func string(_ message: UiMessage) -> String {
        UiMessages.string(message, locale: locale)
    }

    public func string(_ text: UiVerbatimText) -> String {
        UiMessages.string(text, locale: locale)
    }
}
