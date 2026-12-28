import Foundation

public extension Endpoint {
    static func currencies(after: String? = nil, limit: Int? = nil) -> Endpoint {
        pagedGet(path: "/api/v1/currencies", after: after, limit: limit)
    }
}
