import Foundation
import VouchaAPI
import VouchaLocalization

extension ContributionAdmissionFailure {
    func ratingRetryDeadline(receivedAt: Date = Date()) -> Date? {
        let seconds: Int32? = if let value = postingLimit?.retryAfterSeconds.flatMap(Int32.init(exactly:)), value > 0 {
            value
        } else if let retryAfter, retryAfter > 0 {
            Int32(exactly: retryAfter.rounded(.up))
        } else {
            nil
        }
        return seconds.map { receivedAt.addingTimeInterval(TimeInterval($0)) }
    }
}

extension ReviewRatingEdits {
    func statusText(locale: Locale) -> String? {
        guard let retryAt else { return message.map { UiMessages.string($0, locale: locale) } }
        let wait = UiMessages.date(retryAt, time: .standard, locale: locale, timeZone: .current)
        return UiMessages.string(.sharedContributionRetryAfter, parameters: ["wait": wait], locale: locale)
    }
}
