import Foundation
import VouchaAPI
import VouchaLocalization

struct PostingLimitNotice {
    let seconds: Int?
    let canUpgrade: Bool

    init?(_ failure: ContributionAdmissionFailure) {
        guard let limit = failure.postingLimit else { return nil }
        if let value = limit.retryAfterSeconds, value > 0 {
            seconds = value
        } else if let header = failure.retryAfter, header > 0 {
            seconds = Int(exactly: header.rounded(.up))
        } else {
            seconds = nil
        }
        canUpgrade = limit.code == "CONTRIBUTION_QUOTA_EXCEEDED" && limit.canUpgrade == true
    }

    func message(locale: Locale) -> String {
        let intro = UiMessages.string(.sharedContributionLimitPost, locale: locale)
        guard let seconds else {
            return intro + " " + UiMessages.string(.sharedContributionRetryLater, locale: locale)
        }
        let formatter = RelativeDateTimeFormatter()
        formatter.locale = locale
        formatter.dateTimeStyle = .numeric
        let unit: TimeInterval = switch seconds {
        case ..<60: 1
        case ..<3_600: 60
        case ..<86_400: 3_600
        default: 86_400
        }
        let rounded = (TimeInterval(seconds) / unit).rounded(.up) * unit
        let wait = formatter.localizedString(fromTimeInterval: rounded)
        return intro + " " + UiMessages.string(
            .sharedContributionRetryAfter,
            parameters: ["wait": wait],
            locale: locale
        )
    }
}
