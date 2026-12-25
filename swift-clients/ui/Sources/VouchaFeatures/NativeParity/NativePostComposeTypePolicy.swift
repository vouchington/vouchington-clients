import VouchaModels

extension NativePostComposeViewModel {
    var availablePostTypes: [PostType] {
        followUp == nil
            ? Self.availablePostTypes(communityIdOrSlug: communityIdOrSlug, isAdministrator: isAdministrator)
            : [.experience]
    }

    static func normalizedPostType(
        _ postType: PostType,
        communityIdOrSlug: String?,
        isAdministrator: Bool
    ) -> PostType {
        let availableTypes = availablePostTypes(communityIdOrSlug: communityIdOrSlug, isAdministrator: isAdministrator)
        return availableTypes.contains(postType) ? postType : availableTypes[0]
    }

    private static func availablePostTypes(communityIdOrSlug: String?, isAdministrator: Bool) -> [PostType] {
        if communityIdOrSlug?.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty == false {
            return [.discussion, .review, .experience]
        }

        var types: [PostType] = [.discussion, .review, .experience, .link]
        if isAdministrator {
            types.append(contentsOf: [.article, .blogPost])
        }
        return types
    }
}
