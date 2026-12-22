public enum PostType: String, Codable, Hashable, Sendable {
    case discussion, review, experience, comment
    case article, blogPost = "blog_post", story, link
    case topicRecommendation = "topic_recommendation"
}
