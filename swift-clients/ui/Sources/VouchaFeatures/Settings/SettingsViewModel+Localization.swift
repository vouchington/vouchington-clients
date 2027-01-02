import VouchaLocalization

extension SettingsViewModel {
    func localized(_ key: UiMessageKey, parameters: [String: String] = [:]) -> String {
        if let uiLocaleController {
            return uiLocaleController.string(key, parameters: parameters)
        }
        return UiMessages.string(UiMessage(key, parameters: parameters), locale: .english)
    }

    func localized(_ text: UiVerbatimText) -> String {
        if let uiLocaleController {
            return uiLocaleController.string(text)
        }
        return UiMessages.string(text, locale: .english)
    }
}
