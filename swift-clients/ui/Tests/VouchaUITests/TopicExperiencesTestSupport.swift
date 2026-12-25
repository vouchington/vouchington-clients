import Foundation
@testable import VouchaFeatures

/// Canned responses for a topic's Experiences section.
enum TopicExperiencesStub {
    static let posts = "/api/v1/posts"

    /// The topic whose list and summary the producer publishes.
    static let producerTopic = "fixture-rewards-card"

    static func producer() {
        topic(producerTopic)
        CannedFeedURLProtocol.handlers[summaryPath(producerTopic)] = (
            ApiFixtureLoader.data("native.topics.experiences.summary"), 200
        )
        CannedFeedURLProtocol.handlers[posts] = (ApiFixtureLoader.data("native.topics.experiences.list"), 200)
    }

    static func topic(_ slug: String) {
        CannedFeedURLProtocol.handlers["/api/v1/topics/\(slug)"] = (
            Data(#"{"topic":{"id":"id-\#(slug)","slug":"\#(slug)","name":"Topic"}}"#.utf8), 200
        )
    }

    static func summary(_ slug: String, approved: Int, status: Int = 200) {
        let counts = approved > 0 ? #"{"approved":\#(approved)}"# : "{}"
        CannedFeedURLProtocol.handlers[summaryPath(slug)] = (
            Data(#"{"experience_summary":{"outcome_counts":\#(counts),"free_form_count":0}}"#.utf8), status
        )
    }

    static func summaryPath(_ slug: String) -> String {
        "/api/v1/topics/\(slug)/experience-summary"
    }

    /// One page of Experiences, each titled after its id. `facts` is the raw `post_experience_facts` object.
    static func page(_ ids: [String], next: String? = nil, facts: String = "{}") -> Data {
        let results = ids.map { #"{"id":"\#($0)"}"# }.joined(separator: ",")
        let posts = ids.map {
            #""\#($0)":{"id":"\#($0)","slug":"\#($0)-slug","post_type":"experience","title":"Title \#($0)"}"#
        }.joined(separator: ",")
        let cursor = next.map { #""\#($0)""# } ?? "null"
        return Data("""
        {"results":[\(results)],"posts":{\(posts)},"post_experience_facts":\(facts),
         "page_info":{"has_next_page":\(next != nil),"end_cursor":\(cursor)}}
        """.utf8)
    }
}
