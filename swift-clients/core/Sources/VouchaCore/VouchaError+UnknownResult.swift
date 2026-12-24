import Foundation
#if canImport(FoundationNetworking)
    import FoundationNetworking
#endif

public extension VouchaError {
    /// Whether a change whose request failed may still have been made: it was not refused, and it is
    /// not known that nothing was sent. Call it only for a failure from sending the change.
    static func leavesResultUnknown(_ error: any Error) -> Bool {
        guard let error = error as? VouchaError else { return true }
        switch error {
        case let .network(failure): return !neverSentCodes.contains(failure.code)
        case let .api(status, _), let .apiMessage(status, _, _): return !(400 ..< 500).contains(status)
        case .unauthorized, .forbidden, .notFound, .sessionExpired: return false
        case .decodingFailed, .unexpected, .cancelled: return true
        }
    }

    /// Failures to reach the server at all. A lost connection or a timeout is not one of them.
    private static let neverSentCodes: Set<URLError.Code> = [
        .cannotFindHost, .dnsLookupFailed, .cannotConnectToHost, .notConnectedToInternet,
        .secureConnectionFailed, .serverCertificateUntrusted, .serverCertificateHasBadDate,
        .serverCertificateNotYetValid, .serverCertificateHasUnknownRoot
    ]
}
