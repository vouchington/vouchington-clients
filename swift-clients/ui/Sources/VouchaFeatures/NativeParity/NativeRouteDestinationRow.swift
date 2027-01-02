import Foundation
import VouchaLocalization
import VouchaModels

public struct NativeRouteDestinationRow: Identifiable, Hashable, Sendable {
    public let provenance: PublicContentProvenance?
    public let staffProvenance: StaffContentProvenance?
    let showsProofBadge: Bool
    var seriesMembers: [ExperienceSeriesMember] = []
    public let accountType: AccountType?
    public let id: String
    public let icon: String
    public let imageURL: String?
    public let avatarURL: String?
    public let title: String
    public let detail: String
    let titleText: UiVerbatimText
    private let detailText: UiVerbatimText
    public let externalURL: URL?
    public let targetPath: String?
    var impressionItemId: String?
    var topicPostRoute: NativeRouteMatch?
    public let declaredLanguage: String?
    public let detectedLanguage: String?
    public let detailDeclaredLanguage: String?
    public let detailDetectedLanguage: String?

    public init(
        id: String = UUID().uuidString,
        icon: String,
        imageURL: String? = nil,
        avatarURL: String? = nil,
        title: UiVerbatimText,
        detail: UiVerbatimText,
        declaredLanguage: String? = nil,
        detectedLanguage: String? = nil,
        detailDeclaredLanguage: String? = nil,
        detailDetectedLanguage: String? = nil,
        externalURL: URL? = nil,
        targetPath: String? = nil,
        provenance: PublicContentProvenance? = nil,
        staffProvenance: StaffContentProvenance? = nil,
        accountType: AccountType? = nil,
        showsProofBadge: Bool = false
    ) {
        self.provenance = provenance
        self.staffProvenance = staffProvenance
        self.showsProofBadge = showsProofBadge
        self.accountType = accountType
        self.id = id
        self.icon = icon
        self.imageURL = imageURL
        self.avatarURL = avatarURL
        titleText = title
        detailText = detail
        self.title = UiMessages.string(title, locale: .english)
        self.detail = UiMessages.string(detail, locale: .english)
        self.declaredLanguage = declaredLanguage
        self.detectedLanguage = detectedLanguage
        self.detailDeclaredLanguage = detailDeclaredLanguage
        self.detailDetectedLanguage = detailDetectedLanguage
        self.externalURL = externalURL
        self.targetPath = targetPath
    }

    public init(icon: String, title: UiMessage, detail: UiMessage, externalURL: URL? = nil, targetPath: String? = nil) {
        self.init(
            id: UUID().uuidString,
            icon: icon,
            imageURL: nil,
            avatarURL: nil,
            title: .app(title),
            detail: .app(detail),
            externalURL: externalURL,
            targetPath: targetPath
        )
    }

    public func localizedTitle(locale: Locale, timeZone: TimeZone = .current) -> String {
        UiMessages.string(titleText, locale: locale, timeZone: timeZone)
    }

    public func localizedDetail(locale: Locale, timeZone: TimeZone = .current) -> String {
        UiMessages.string(detailText, locale: locale, timeZone: timeZone)
    }

    public static func == (lhs: NativeRouteDestinationRow, rhs: NativeRouteDestinationRow) -> Bool {
        lhs.icon == rhs.icon && lhs.imageURL == rhs.imageURL && lhs.avatarURL == rhs.avatarURL
            && lhs.title == rhs.title && lhs.detail == rhs.detail
            && lhs.declaredLanguage == rhs.declaredLanguage && lhs.detectedLanguage == rhs.detectedLanguage
            && lhs.detailDeclaredLanguage == rhs.detailDeclaredLanguage
            && lhs.detailDetectedLanguage == rhs.detailDetectedLanguage
            && lhs.externalURL == rhs.externalURL && lhs.targetPath == rhs.targetPath
            && lhs.topicPostRoute == rhs.topicPostRoute
            && lhs.provenance == rhs.provenance
            && lhs.staffProvenance == rhs.staffProvenance
            && lhs.showsProofBadge == rhs.showsProofBadge
            && lhs.accountType == rhs.accountType
            && lhs.seriesMembers == rhs.seriesMembers
    }

    public func hash(into hasher: inout Hasher) {
        hasher.combine(provenance?.via)
        hasher.combine(provenance?.app?.kind)
        hasher.combine(provenance?.app?.key)
        hasher.combine(provenance?.app?.hostname)
        hasher.combine(provenance?.app?.clientId)
        hasher.combine(provenance?.app?.clientName)
        hasher.combine(staffProvenance)
        hasher.combine(showsProofBadge)
        hasher.combine(accountType)
        hasher.combine(icon)
        hasher.combine(imageURL)
        hasher.combine(avatarURL)
        hasher.combine(title)
        hasher.combine(detail)
        hasher.combine(declaredLanguage)
        hasher.combine(detectedLanguage)
        hasher.combine(detailDeclaredLanguage)
        hasher.combine(detailDetectedLanguage)
        hasher.combine(externalURL)
        hasher.combine(targetPath)
        hasher.combine(topicPostRoute)
    }
}
