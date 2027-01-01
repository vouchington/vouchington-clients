import VouchaModels
import XCTest

/// Fixture-driven DTO field-completeness + consumer-coverage gates (#6773). Converts the
/// reactive "reviewer catches a missing response field" pattern (#6472, #6673, #6604, #6377)
/// into a local red test: every fixture in `ApiFixtureCoverage.registry` must round-trip every
/// field through its DTO, and every swift-core/swift-ui-consumed fixture must be registered.
final class ApiFixtureCoverageTests: XCTestCase {
    func testCurrentOAuthBrokerFixturePreservesCapabilityFields() throws {
        let fixture = try XCTUnwrap(ApiFixtureCoverage.registry.first {
            $0.id == "native.oauth.providers.broker-capabilities"
        })
        try fixture.run(fixture.id)
    }

    func testTopicFixturesDecodeImagePlacements() throws {
        let search = try makeVouchaDecoder().decode(
            TopicSearchResponse.self,
            from: ApiFixtureLoader.data("web.topics.search.default")
        )
        let detail = try makeVouchaDecoder().decode(
            TopicDetailResponse.self,
            from: ApiFixtureLoader.data("web.topics.show.default")
        )

        XCTAssertEqual(search.topics["topic-1"]?.logoImagePlacement?.placementRevision, 3)
        XCTAssertEqual(search.topics["topic-1"]?.heroImagePlacement?.placementRevision, 4)
        XCTAssertEqual(detail.topic.logoImagePlacement?.placementRevision, 3)
        XCTAssertEqual(detail.topic.heroImagePlacement?.placementRevision, 4)
    }

    func testTopicSearchAndDetailRegistryPreserveVerifiedResponseFields() throws {
        let topicIds = Set(["web.topics.search.default", "web.topics.show.default"])
        let fixtures = webCommunityApiFixtureCoverage.filter { topicIds.contains($0.id) }
        XCTAssertEqual(Set(fixtures.map(\.id)), topicIds)

        for fixture in fixtures {
            try fixture.run(fixture.id)
        }
    }

    func testPrivateUserFixturePreservesRequiredContractFields() throws {
        let data = ApiFixtureLoader.data("swift.my.identity.default")

        let identity = try makeVouchaDecoder().decode(IdentityCoverageEnvelope.self, from: data).identity
        XCTAssertEqual(identity.entityType, "user")
        XCTAssertNil(identity.accountType)
        XCTAssertEqual(identity.cardsVisibility, .everyone)
        XCTAssertEqual(identity.directMessagesAudience, .users)
        XCTAssertEqual(identity.defaultPostPrivacy, "public")
        XCTAssertEqual(identity.moderationEmailDaysOfWeek, [1, 2, 3, 4, 5])
    }

    func testSavingFederationChangesOnlyThePreferenceOnTheCurrentIdentity() throws {
        let data = ApiFixtureLoader.data("swift.my.identity.default")
        let identity = try makeVouchaDecoder().decode(IdentityCoverageEnvelope.self, from: data).identity
        let enabled = identity.fediverseFederationEnabled != true
        let updated = identity.withFederationEnabled(enabled)
        XCTAssertNotEqual(identity.fediverseFederationEnabled, enabled)
        XCTAssertEqual(updated.fediverseFederationEnabled, enabled)
        XCTAssertEqual(updated.id, identity.id)
        XCTAssertEqual(updated.username, identity.username)
        XCTAssertEqual(updated.roles, identity.roles)
    }

    func testRegisteredFixturesRoundTripThroughTheirDTO() {
        XCTAssertEqual(ApiFixtureCoveragePolicy.roundTripFailures(ApiFixtureCoverage.registry), [])
    }

    func testEveryConsumedFixtureIsRegistered() {
        let unaccounted = ApiFixtureCoveragePolicy.unregistered(
            ApiFixtureLoader.swiftBodyFixtures,
            registered: Set(ApiFixtureCoverage.registry.map(\.id))
        )
        XCTAssertTrue(
            unaccounted.isEmpty,
            "Fixtures consumed by swift-core/swift-ui but not registered: \(unaccounted)"
        )
    }
}
