import SwiftUI
import VouchaAPI
import VouchaLocalization

struct ArticleReadFeedback {
    let reason: UiVerbatimText
    let retryAt: Date?

    init(_ error: Error) {
        if let limit = error as? ArticleReadRateLimit {
            reason = .message(.sharedRateLimitRetryLater)
            retryAt = limit.retryAt
        } else {
            let refusal = error as? ArticleReadRefusal
            retryAt = refusal?.retryAt
            if refusal?.staffMfaRequired == true {
                reason = .message(.sharedStaffMfaBannerBody)
            } else if let message = refusal?.userMessage, !message.isEmpty {
                reason = .verbatim(message)
            } else {
                reason = .message(.extractedMyFediverseFollowingSaveFailed)
            }
        }
    }
}

struct ArticleReadWarning: View {
    let feedback: ArticleReadFeedback
    let locale: Locale

    var body: some View {
        Text(verbatim: UiMessages.string(feedback.reason, locale: locale))
        if let retryAt = feedback.retryAt {
            let wait = UiMessages.date(retryAt, time: .standard, locale: locale, timeZone: .current)
            Text(UiMessages.string(.sharedContributionRetryAt, parameters: ["wait": wait], locale: locale))
        }
    }
}
