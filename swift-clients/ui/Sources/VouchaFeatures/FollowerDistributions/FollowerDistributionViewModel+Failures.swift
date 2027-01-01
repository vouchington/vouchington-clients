import VouchaAPI
import VouchaCore
import VouchaLocalization

extension FollowerDistributionViewModel {
    func recordSubmissionFailure(_ failure: Error) {
        guard let refusal = failure as? FollowerDistributionFailure else {
            error = vouchaError(failure)
            return
        }
        error = .api(statusCode: refusal.statusCode, preconditionCode: nil)
        submissionFailure = refusal
    }

    func failureMessage(fallback: UiMessageKey) -> UiVerbatimText {
        if case .network = error { return .message(.extractedAuthLoginFormUnableToConnectPleaseTryAgainA2f03233) }
        switch error?.apiStatusCode {
        case 408: return .message(.extractedAuthLoginFormUnableToConnectPleaseTryAgainA2f03233)
        case 429:
            guard let deadline = submissionFailure?.retryAt else { return .message(.sharedRateLimitRetryLater) }
            return .joined([
                .message(.sharedRateLimitRetryLater),
                .message(.nativeSwiftRouteSurfaceDateValue, dateParameters: [
                    "date": .init(deadline, dateStyle: .numeric, timeStyle: .standard)
                ])
            ], separator: " ")
        case 503: return .message(.extractedCommunitiesPersonalEvalsUnavailable)
        default:
            if let message = submissionFailure?.userMessage { return .verbatim(message) }
            return .message(fallback)
        }
    }
}
