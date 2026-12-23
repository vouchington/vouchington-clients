import Foundation
@testable import VouchaAPI
import VouchaCore
import VouchaModels
import XCTest

let dynamicConfigApiFixtureCoverage: [RegisteredFixture] = [
    RegisteredFixture(id: "native.feature-flags.default") {
        try assertFixtureCoversDTO($0, as: FeatureFlagsResponse.self)
    },
    RegisteredFixture(id: "native.captcha-config.default") {
        try assertFixtureCoversDTO($0, as: CaptchaConfigResponse.self)
    },
    RegisteredFixture(id: "native.hacker-news-config.default") {
        try assertFixtureCoversDTO($0, as: HackerNewsConfigResponse.self)
    },
    RegisteredFixture(id: "native.dynamic-config.namespaces.developer") {
        try assertFixtureCoversDTO($0, as: DynamicConfigNamespacesResponse.self)
    },
    RegisteredFixture(id: "native.dynamic-config.namespace.typed") {
        try assertFixtureCoversDTO($0, as: DynamicConfigNamespaceResponse.self)
    },
    RegisteredFixture(id: "native.dynamic-config.namespace.string") {
        try assertFixtureCoversDTO($0, as: DynamicConfigNamespaceResponse.self)
    },
    RegisteredFixture(id: "native.dynamic-config.namespace.integer") {
        try assertFixtureCoversDTO($0, as: DynamicConfigNamespaceResponse.self)
    },
    RegisteredFixture(id: "native.dynamic-config.update.changed") {
        try assertFixtureCoversDTO($0, as: DynamicConfigUpdateResponse.self)
    },
    RegisteredFixture(id: "native.dynamic-config.update.no-op") {
        try assertFixtureCoversDTO($0, as: DynamicConfigUpdateResponse.self)
    },
    RegisteredFixture(id: "native.dynamic-config.update.conflict") {
        let data = ApiFixtureLoader.data($0)
        let code = try JSONDecoder().decode(APIErrorPayload.self, from: data).code
        XCTAssertThrowsError(try DynamicConfigConflictFailure.check(statusCode: 409, code: code, data: data)) {
            XCTAssertEqual(
                $0 as? DynamicConfigConflictFailure,
                DynamicConfigConflictFailure(current: [.init(name: "fediverse", value: .boolean(false))])
            )
        }
    },
    RegisteredFixture(id: "native.dynamic-config.update.conflict-related-settings") {
        let data = ApiFixtureLoader.data($0)
        let code = try JSONDecoder().decode(APIErrorPayload.self, from: data).code
        XCTAssertThrowsError(try DynamicConfigConflictFailure.check(statusCode: 409, code: code, data: data)) {
            XCTAssertEqual(($0 as? DynamicConfigConflictFailure)?.current.count, 18)
        }
    },
    RegisteredFixture(id: "native.dynamic-config.update.saved-without-history") {
        let code = try JSONDecoder().decode(APIErrorPayload.self, from: ApiFixtureLoader.data($0)).code
        XCTAssertTrue(DynamicConfigSaveFailure.isSavedWithoutHistory(
            VouchaError.api(statusCode: 500, preconditionCode: code)
        ))
    },
    RegisteredFixture(id: "native.dynamic-config.history.default") {
        try assertFixtureCoversDTO($0, as: DynamicConfigHistoryResponse.self)
    }
]

let dynamicConfigEndpointFixtureCoverage: [String: Endpoint] = [
    "native.feature-flags.default": Endpoint.featureFlags,
    "native.captcha-config.default": Endpoint.captchaConfig,
    "native.hacker-news-config.default": Endpoint.hackerNewsConfig,
    "native.dynamic-config.namespaces.developer": Endpoint.dynamicConfigNamespaces,
    "native.dynamic-config.namespace.typed": Endpoint.dynamicConfigNamespace("recaptcha-config"),
    "native.dynamic-config.namespace.string": Endpoint.dynamicConfigNamespace("app-attestation-config"),
    "native.dynamic-config.namespace.integer": Endpoint.dynamicConfigNamespace("post-content-limits-config"),
    "native.dynamic-config.update.changed": Endpoint.updateDynamicConfigNamespace(
        "feature-flags",
        field: "fediverse",
        value: .boolean(true),
        expected: .boolean(false)
    ),
    "native.dynamic-config.update.no-op": Endpoint.updateDynamicConfigNamespace(
        "feature-flags",
        field: "fediverse",
        value: .boolean(false),
        expected: .boolean(false)
    ),
    "native.dynamic-config.update.conflict": Endpoint.updateDynamicConfigNamespace(
        "feature-flags",
        field: "fediverse",
        value: .boolean(false),
        expected: .boolean(true)
    ),
    "native.dynamic-config.update.conflict-related-settings": Endpoint.updateDynamicConfigNamespace(
        "vote-weight-config",
        field: "threshold_30_days_ms",
        value: .number(1_296_000_000),
        expected: .number(2_592_000_000)
    ),
    "native.dynamic-config.update.saved-without-history": Endpoint.updateDynamicConfigNamespace(
        "feature-flags",
        field: "fediverse",
        value: .boolean(true),
        expected: .boolean(false)
    ),
    "native.dynamic-config.history.default": Endpoint.dynamicConfigHistory("feature-flags")
]
