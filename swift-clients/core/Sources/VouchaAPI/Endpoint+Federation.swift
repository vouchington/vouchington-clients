public extension Endpoint {
    static func setFederation(userID: String, enabled: Bool) -> Endpoint {
        Endpoint(
            .PATCH,
            path: "/api/v1/users/\(pathSegment(userID))",
            body: ["is_fediverse_federation_enabled": enabled]
        )
    }
}
