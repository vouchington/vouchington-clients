public extension Endpoint {
    static func userShares(userId: String, after: String? = nil) -> Endpoint {
        pagedGet(path: "/api/v1/users/\(pathSegment(userId))/shares", after: after, limit: 25)
    }
}
