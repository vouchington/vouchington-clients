import Foundation
#if canImport(FoundationNetworking)
    import FoundationNetworking
#endif
import VouchaCore
import XCTest

final class VouchaErrorUnknownResultTests: XCTestCase {
    func testAnUnusableAnswerLeavesTheResultUnknown() {
        let failures: [any Error] = [
            VouchaError.network(URLError(.networkConnectionLost)),
            VouchaError.network(URLError(.timedOut)),
            VouchaError.network(URLError(.cancelled)),
            VouchaError.api(statusCode: 500, preconditionCode: nil),
            VouchaError.api(statusCode: 503, preconditionCode: "UNAVAILABLE"),
            VouchaError.decodingFailed(.dataCorrupted(.init(codingPath: [], debugDescription: "not JSON"))),
            VouchaError.cancelled,
            CancellationError()
        ]
        for failure in failures {
            XCTAssertTrue(VouchaError.leavesResultUnknown(failure), "\(failure)")
        }
    }

    func testARefusalOrAnUnreachedServerDoesNot() {
        let failures: [VouchaError] = [
            .unauthorized,
            .forbidden(preconditionCode: nil),
            .notFound,
            .api(statusCode: 409, preconditionCode: nil),
            .apiMessage(statusCode: 422, preconditionCode: nil, message: "No"),
            .api(statusCode: 429, preconditionCode: nil),
            .network(URLError(.cannotConnectToHost)),
            .network(URLError(.cannotFindHost)),
            .network(URLError(.notConnectedToInternet)),
            .network(URLError(.secureConnectionFailed))
        ]
        for failure in failures {
            XCTAssertFalse(VouchaError.leavesResultUnknown(failure), "\(failure)")
        }
    }
}
