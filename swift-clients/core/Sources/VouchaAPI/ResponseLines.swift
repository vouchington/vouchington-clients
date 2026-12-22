import Foundation
#if canImport(FoundationNetworking)
    import FoundationNetworking
#endif

struct ResponseLines {
    let lines: AsyncThrowingStream<String, Error>
    let response: URLResponse
    let body: Data
}
