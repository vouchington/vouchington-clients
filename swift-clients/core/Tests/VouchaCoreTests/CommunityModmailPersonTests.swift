@testable import VouchaModels
import XCTest

final class CommunityModmailPersonTests: XCTestCase {
    private let decoder = makeVouchaDecoder()

    func testNamesFixtureCoversEveryWayOfNamingSomeone() throws {
        let threads = try decoder.decode(
            CommunityModmailThreadsResponse.self,
            from: ApiFixtureLoader.data("web.communities.modmail.names")
        ).results

        XCTAssertEqual(threads.map(\.subjectPerson), [
            .username("testuser", profilePath: "/user/testuser"),
            .member(profilePath: "/user/user-without-username"),
            .deleted,
            .username("testuser", profilePath: "/user/testuser"),
            .username("testuser", profilePath: "/user/testuser"),
            .anonymous
        ])
        XCTAssertEqual(threads.map(\.assignedModeratorPerson), [
            .username("moderator", profilePath: "/user/moderator"),
            nil,
            nil,
            .member(profilePath: "/user/user-moderator-without-username"),
            .deleted,
            nil
        ])
        XCTAssertNil(threads.last?.subjectUserId)
        XCTAssertEqual(threads.map(\.subjectPerson.profilePath)[2], nil)
    }

    func testThreadFixtureDecodesTheNames() throws {
        let thread = try decoder.decode(
            CommunityModmailThreadResponse.self,
            from: ApiFixtureLoader.data("web.communities.modmail-thread.default")
        ).thread

        XCTAssertEqual(thread.communityName, "Test Community")
        XCTAssertEqual(thread.subjectPerson, .username("testuser", profilePath: "/user/testuser"))
        XCTAssertEqual(thread.assignedModeratorPerson, .username("moderator", profilePath: "/user/moderator"))
    }

    func testMessagesRouteTreatsEveryoneButAKnownSubjectAsStaff() throws {
        let thread = try decoder.decode(
            CommunityModmailThreadResponse.self,
            from: ApiFixtureLoader.data("web.communities.modmail-thread.default")
        ).thread

        XCTAssertTrue(thread.isViewedByStaff(currentUserId: "user-moderator"))
        XCTAssertFalse(thread.isViewedByStaff(currentUserId: "user-1"))
        XCTAssertFalse(thread.isViewedByStaff(currentUserId: nil))
    }
}
