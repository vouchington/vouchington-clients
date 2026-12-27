import Foundation
import VouchaModels

public extension Endpoint {
    static func experienceSubjects() -> Endpoint {
        Endpoint(.GET, path: "/api/v1/my/experience-subjects")
    }

    static func experienceProfile(subjectId: String?) -> Endpoint {
        Endpoint(
            .GET, path: "/api/v1/my/financial-profile",
            queryItems: subjectId.map { [URLQueryItem(name: "subject_individual_id", value: $0)] } ?? []
        )
    }

    static func updateExperienceProfile(postId: String, changes: [String: CreatePostJSONValue]) -> Endpoint {
        Endpoint(
            .PUT, path: "/api/v1/my/financial-profile",
            queryItems: [.init(name: "experience_post_id", value: postId)],
            body: changes
        )
    }

    static func saveApprovedExperience(postId: String) -> Endpoint {
        Endpoint(.PUT, path: "/api/v1/my/experience-profile-records/\(pathSegment(postId))", body: [String: String]())
    }
}
