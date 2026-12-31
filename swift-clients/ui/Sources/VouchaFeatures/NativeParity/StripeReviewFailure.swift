import Foundation
import VouchaCore
import VouchaLocalization

struct StripeReviewFailure {
    let notice: UiVerbatimText
    let correctable: Bool

    init(_ error: Error, creating: Bool) {
        switch (creating, error as? VouchaError) {
        case (true, .api(400, "INVALID_INPUT")), (true, .apiMessage(400, "INVALID_INPUT", _)):
            notice = .message(.sharedMembershipStripeReviewInvalid)
            correctable = true
        case (true, .api(409, "CONFLICT")), (true, .apiMessage(409, "CONFLICT", _)):
            notice = .message(.sharedMembershipStripeReviewDuplicate)
            correctable = false
        default:
            notice = error.isRefusal ? Self.read(error) : .message(.sharedMembershipStripeReviewUnknown)
            correctable = false
        }
    }

    static func read(_ error: Error) -> UiVerbatimText {
        refusal(error) ?? .message(.nativeSwiftModerationReportsActionFailed)
    }

    private static func refusal(_ error: Error) -> UiVerbatimText? {
        guard case let .apiMessage(status, _, message) = error as? VouchaError,
              (400 ..< 500).contains(status), !message.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty
        else { return nil }
        return .userContent(message)
    }
}
