import Foundation
import VouchaModels
import VouchaTestSupport
import XCTest

final class ExperienceReferralTests: XCTestCase {
    func testProgramTopicUsesItsOwnIdAndSurvivesPostHydration() throws {
        let post = try decodePost()
        XCTAssertEqual(post.experienceReferralProgramId, "referral-program-1")
        var copy = post
        copy.experienceReferralTopics = nil
        XCTAssertNil(copy.experienceReferralProgramId)
        copy.inheritExperience(from: post)
        XCTAssertEqual(copy.experienceReferralProgramId, "referral-program-1")
    }

    func testFirstLinkedProgramPrecedesALaterProgramTopic() throws {
        var post = try decodePost()
        let unlinked = try JSONDecoder.vouchaFixtureDecoder.decode(
            ExperienceReferralTopic.self,
            from: Data(
                #"{"id":"t","topic_type":"card","slug":"c","referral_program_id":null,"referral_program_slug":null}"#
                    .utf8
            )
        )
        var linked = unlinked
        linked.referralProgramId = "linked"
        post.experienceReferralTopics?.insert(contentsOf: [unlinked, linked], at: 0)
        XCTAssertEqual(post.experienceReferralProgramId, "linked")
        post.experienceReferralTopics = [unlinked]
        XCTAssertNil(post.experienceReferralProgramId)
    }

    private func decodePost() throws -> Post {
        try JSONDecoder.vouchaFixtureDecoder.decode(
            PostEnvelope.self, from: ApiFixtureLoader.data("native.posts.experience-referral")
        ).post
    }
}
