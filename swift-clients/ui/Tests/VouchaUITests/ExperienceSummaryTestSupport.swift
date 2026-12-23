import Foundation
import VouchaModels

func makeExperiencePost(
    template: String?,
    details: [String: String]?,
    postType: PostType = .experience,
    placeholderState: String? = nil,
    clearanceStatus: ClearanceStatus = .approved
) throws -> Post {
    var post = Post(
        id: "post-1", slug: "post-1", postType: postType,
        title: "Report", markdown: "Private body", html: nil,
        parentId: nil, rootId: nil, createdById: "user-1",
        createdAt: Date(timeIntervalSince1970: 0), broadcast: nil,
        privacy: .public, isAnonymous: false, communityId: nil,
        clearanceStatus: clearanceStatus, placeholderState: placeholderState
    )
    post.experienceTemplateKey = template
    if let details {
        let decoder = JSONDecoder()
        decoder.keyDecodingStrategy = .convertFromSnakeCase
        post.structuredData = try decoder.decode(
            ExperienceDetails.self, from: JSONSerialization.data(withJSONObject: details)
        )
    }
    return post
}
