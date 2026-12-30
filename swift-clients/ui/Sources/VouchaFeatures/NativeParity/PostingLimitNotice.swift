import Foundation
import VouchaAPI
import VouchaLocalization

struct PostingLimitNotice {
    let retryAt: Date?
    let canUpgrade: Bool

    init?(_ failure: ContributionAdmissionFailure, receivedAt: Date = Date()) {
        let seconds: Int?
        guard let limit = failure.postingLimit else { return nil }
        if let value = limit.retryAfterSeconds, value > 0 {
            seconds = value
        } else if let header = failure.retryAfter, header > 0 {
            seconds = Int(exactly: header.rounded(.up))
        } else {
            seconds = nil
        }
        retryAt = seconds.flatMap(Int32.init(exactly:)).map { receivedAt.addingTimeInterval(TimeInterval($0)) }
        canUpgrade = limit.code == "CONTRIBUTION_QUOTA_EXCEEDED" && limit.canUpgrade == true
    }

    func message(locale: Locale) -> String {
        let intro = UiMessages.string(.sharedContributionLimitPost, locale: locale)
        guard let retryAt else {
            return intro + " " + UiMessages.string(.sharedContributionRetryLater, locale: locale)
        }
        let wait = retryAt.formatted(
            Date.FormatStyle(date: .abbreviated, time: .standard).locale(locale)
        )
        return intro + " " + UiMessages.string(
            .sharedContributionRetryAfter,
            parameters: ["wait": wait],
            locale: locale
        )
    }
}
