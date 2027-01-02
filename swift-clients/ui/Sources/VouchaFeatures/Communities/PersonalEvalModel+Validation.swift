import Foundation
import VouchaCore
import VouchaLocalization

extension PersonalEvalModel {
    var canCreate: Bool {
        [rule, sample]
            .allSatisfy { !$0.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty && $0.utf16.count <= 10_000 }
    }

    static func refusal(_ error: Error, saving: Bool) -> UiMessageKey? {
        switch error {
        case let VouchaError.api(status, code), let VouchaError.apiMessage(status, code, _):
            switch status {
            case 400 where code == "EVAL_CASES_RULE_ACTION_CHANGED": .evalsCasesRuleActionChanged
            case 400 where saving: .nativePersonalEvalsKeyRejected
            case 400, 409, 422: .extractedCommunitiesPersonalEvalsFailed
            case 429: .sharedRateLimitRetryLater
            case 503: .extractedCommunitiesPersonalEvalsUnavailable
            default: nil
            }
        default: nil
        }
    }
}
