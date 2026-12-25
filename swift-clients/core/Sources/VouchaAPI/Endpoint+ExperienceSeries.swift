public extension Endpoint {
    static func experienceSeriesRelationships(after: String? = nil) -> Endpoint {
        pagedGet(path: "/api/v1/my/experience-series", after: after, limit: 25)
    }

    /// Removes by relationship, so it works when no experience in the series is readable.
    static func removeExperienceSeriesRelationship(id: String, predicate: String) -> Endpoint {
        Endpoint(.DELETE, path: "/api/v1/my/experience-series/\(pathSegment(id))/\(predicate)")
    }
}
