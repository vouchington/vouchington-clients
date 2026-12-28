import Foundation
import VouchaDesignSystem
import VouchaLocalization

extension NativeHtmlContent {
    static func plainText(
        html: String?,
        fallback: String? = nil,
        locale: Locale = Locale(identifier: UiLocale.english.rawValue)
    ) -> String {
        String(NativeHtmlText.attributedText(html: html, fallback: fallback, locale: locale).characters)
    }
}
