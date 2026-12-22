import VouchaCore
import VouchaLocalization

/// Localized recovery for a refused follow or subscribe, matched on the public error code.
func relationLimitMessage(for error: Error, predicate: String) -> UiVerbatimText? {
    switch error {
    case VouchaError.api(409, "RELATION_LIMIT_REACHED"),
         VouchaError.apiMessage(409, "RELATION_LIMIT_REACHED", _):
        switch predicate {
        case "follow": .message(.sharedRelationLimitFollow)
        case "subscribe": .message(.sharedRelationLimitSubscribe)
        default: nil
        }
    default:
        nil
    }
}
