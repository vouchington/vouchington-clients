import Foundation
import VouchaAPI
import VouchaLocalization

struct PostingLimitNotice {
    let retryAt: Date?
    let canUpgrade: Bool

    init?(_ failure: ContributionAdmissionFailure, receivedAt: Date = Date()) {
        guard let limit = failure.postingLimit else { return nil }
        retryAt = failure.postingRetryDeadline(receivedAt: receivedAt)
        canUpgrade = limit.code == "CONTRIBUTION_QUOTA_EXCEEDED" && limit.canUpgrade == true
    }

    func message(locale: Locale) -> String {
        let intro = UiMessages.string(.sharedContributionLimitPost, locale: locale)
        guard let retryAt else {
            return intro + " " + UiMessages.string(.sharedContributionRetryLater, locale: locale)
        }
        let wait = UiMessages.date(retryAt, time: .standard, locale: locale, timeZone: .current)
        return intro + " " + UiMessages.string(
            .sharedContributionRetryAfter,
            parameters: ["wait": wait],
            locale: locale
        )
    }
}

extension NativeCommentThreadComposerSheet {
    var admissionErrorMessage: String? {
        guard case let .error(.api(_, code)) = viewModel?.mutationState else { return nil }
        if let limit = viewModel?.replyLimit {
            guard limit.draft == composer.id else { return nil }
            return limit.notice.message(locale: nativeUiLocale)
        }
        return NativeContributionAdmissionPresentation.messageKey(code).map {
            UiMessages.string($0, locale: nativeUiLocale)
        }
    }
}
