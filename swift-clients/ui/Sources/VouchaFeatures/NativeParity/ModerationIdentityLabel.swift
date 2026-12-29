import Foundation
import VouchaLocalization

func moderationIdentityLabel(
    displayName: String?, username: String?, isDeleted: Bool? = nil, locale: Locale
) -> String {
    if isDeleted == true { return UiMessages.string(.sharedUserDeletedUser, locale: locale) }
    let fallback: UiMessageKey = isDeleted == false ? .sharedUserUnnamedUser : .nativeSwiftRouteSurfaceNotAvailable
    return [displayName, username].compactMap { $0?.trimmedOrNil }.first
        ?? UiMessages.string(fallback, locale: locale)
}
