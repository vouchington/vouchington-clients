import VouchaCore
import VouchaLocalization

extension DeliveryNoteReports {
    static func failure(for error: Error) -> UiMessageKey {
        guard let error = error as? VouchaError else { return .nativeSwiftDetailReportFailed }
        if case .network = error { return .extractedAuthLoginFormUnableToConnectPleaseTryAgainA2f03233 }
        if error.apiStatusCode == 400 || error.apiCode == VouchaError.turnstileTokenRequired {
            return .extractedAuthMfaStepUnableToVerifyPleaseTryAgainB7979b96
        }
        switch error.apiStatusCode {
        case 429: return .sharedRateLimitRetryLater
        case 408: return .extractedAuthLoginFormUnableToConnectPleaseTryAgainA2f03233
        case 502, 503, 504: return .extractedCommunitiesPersonalEvalsUnavailable
        case 422: return .sharedExperienceFormSubmitInvalid
        default: return .nativeSwiftDetailReportFailed
        }
    }
}
