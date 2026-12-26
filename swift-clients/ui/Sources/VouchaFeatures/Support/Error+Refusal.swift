import VouchaCore

extension Error {
    /// The server answered that it did not make the change. Anything else leaves the result unknown.
    var isRefusal: Bool {
        switch self as? VouchaError {
        case .unauthorized, .sessionExpired, .forbidden, .notFound: true
        case let .api(status, _), let .apiMessage(status, _, _): (400 ..< 500).contains(status) && status != 408
        default: false
        }
    }
}
