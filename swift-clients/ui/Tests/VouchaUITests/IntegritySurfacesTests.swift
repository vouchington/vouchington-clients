import ViewInspector
import VouchaCore
@testable import VouchaFeatures
import VouchaModels
import XCTest

@MainActor
final class IntegritySurfacesTests: XCTestCase {
    func testReportCardRendersEvidenceCountsLifecycleAndCanonicalUserDestination() throws {
        let flag = try IntegrityTestSupport.reportFlag(
            postId: nil,
            userId: "user-1",
            resolution: "penalized"
        )
        let viewModel = ReportIntegrityViewModel(service: nil, viewerTier: .administrator)
        viewModel.flags = [flag]
        viewModel.penalizedReporterCounts[flag.id] = 3
        var path: String?
        let inspection = try ReportIntegritySurface(
            viewModel: viewModel,
            onNavigate: { path = $0 }
        ).inspect()

        XCTAssertNoThrow(try inspection.find(text: "Suspected mass report abuse"))
        XCTAssertThrowsError(try inspection.find(text: "report-1"))
        XCTAssertNoThrow(try inspection.find(text: "5"))
        XCTAssertNoThrow(try inspection.find(text: "60%"))
        XCTAssertNoThrow(try inspection.find(text: "Mark penalized"))
        XCTAssertThrowsError(try inspection.find(text: "admin-1"))
        XCTAssertNoThrow(try inspection.find(text: "Not available"))
        XCTAssertNoThrow(try inspection.find(text: "Penalized reporters: 3"))
        XCTAssertThrowsError(try inspection.find(text: "evidence: captured"))
        XCTAssertThrowsError(try inspection.find(text: "window_minutes: 30"))
        XCTAssertNoThrow(try inspection.find(button: "Evidence"))
        XCTAssertThrowsError(try inspection.find(button: "Dismiss"))

        try inspection.find(button: "Reported post").tap()
        XCTAssertEqual(path, "/user/user-1")
    }

    func testReportPostAndRssTargetsUseProducerLabels() throws {
        let post = try IntegrityTestSupport.reportFlag(id: "post-flag")
        let rss = try IntegrityTestSupport.reportFlag(
            id: "rss-flag",
            postId: nil,
            rssFeedItemId: "rss-1"
        )
        let viewModel = ReportIntegrityViewModel(service: nil, viewerTier: .administrator)
        viewModel.flags = [post, rss]
        let inspection = try ReportIntegritySurface(viewModel: viewModel).inspect()

        XCTAssertNoThrow(try inspection.find(text: "Reported post"))
        XCTAssertNoThrow(try inspection.find(text: "Reported post"))
        XCTAssertThrowsError(try inspection.find(button: "Reported post"))
        XCTAssertThrowsError(try inspection.find(button: "Reported post"))
    }

    func testLoadingEmptyInitialAndContinuationErrorsRenderRetryStates() throws {
        let report = ReportIntegrityViewModel(service: nil, viewerTier: .administrator)
        report.initialErrorMessage = "Initial failed."
        var inspection = try ReportIntegritySurface(viewModel: report).inspect()
        XCTAssertNoThrow(try inspection.find(text: "Unable to load integrity records."))
        XCTAssertNoThrow(try inspection.find(button: "Retry"))

        report.initialErrorMessage = nil
        inspection = try ReportIntegritySurface(viewModel: report).inspect()
        XCTAssertNoThrow(try inspection.find(text: "No flags"))

    }

    func testRoutesRejectModeratorSupportMemberAndAnonymousViewers() throws {
        let route = try XCTUnwrap(NativeRouteCatalog.matchingRoute(for: "/report-integrity/flags"))
        let viewers: [(Bool, Bool, Bool, Bool)] = [
            (false, false, false, false),
            (true, false, false, false),
            (true, false, true, false),
            (true, false, false, true)
        ]

        for (isSignedIn, isAdmin, isModerator, isSupport) in viewers {
            let inspection = try NativeRouteDestinationView(
                entry: route.entry,
                routeMatch: route.match,
                isSignedIn: isSignedIn,
                isAdministrator: isAdmin,
                isSiteModerator: isModerator,
                isCustomerSupport: isSupport
            ).inspect()
            let title = isSignedIn ? "Administrator required" : "Sign in required"
            XCTAssertNoThrow(try inspection.find(text: title))
            XCTAssertThrowsError(try inspection.find(button: "Investigate and penalize reporters"))
        }
    }

    func testAdministratorRoutesUseDedicatedReportSurfaces() throws {
        for path in IntegrityRouteKind.allCases.map(\.rawValue) {
            let route = try XCTUnwrap(NativeRouteCatalog.matchingRoute(for: path))
            let inspection = try NativeRouteDestinationView(
                entry: route.entry,
                routeMatch: route.match,
                isSignedIn: true,
                isAdministrator: true
            ).inspect()

            let title = path.contains("penalties")
                ? "Report integrity penalties"
                : "Report integrity flags"
            XCTAssertNoThrow(try inspection.find(text: title))
            XCTAssertNoThrow(try inspection.find(text: path.contains("penalties") ? "Active" : "Pending"))
            XCTAssertNoThrow(try inspection.find(text: path.contains("penalties") ? "Revoked" : "Resolved"))
            XCTAssertNoThrow(try inspection.find(text: "All"))
        }
    }

    func testReportTargetPresentationCoversEverySupportedTarget() throws {
        let targets = try [
            reportIntegrityTarget(IntegrityTestSupport.reportFlag()),
            reportIntegrityTarget(IntegrityTestSupport.reportFlag(postId: nil, userId: "user-1")),
            reportIntegrityTarget(IntegrityTestSupport.reportFlag(postId: nil, hostnameId: "domain-1")),
            reportIntegrityTarget(IntegrityTestSupport.reportFlag(postId: nil, rssFeedItemId: "rss-1")),
            reportIntegrityTarget(IntegrityTestSupport.reportFlag(postId: nil))
        ]

        XCTAssertEqual(targets.map(\.id), ["post-1", "user-1", "domain-1", "rss-1", "report-1"])
        XCTAssertEqual(targets.map(\.path), [
            nil,
            "/user/user-1",
            "/domain/domain-1",
            nil,
            nil
        ])
    }

    func testIntegrityDetailsRendersEveryJSONValueInStableOrder() {
        let details: [String: DecodedJSONValue] = [
            "string": .string("captured"),
            "object": .object(["z": .null, "a": .bool(false)]),
            "number": .number(30),
            "null": .null,
            "bool": .bool(true),
            "array": .array([.string("item"), .number(2)])
        ]

        XCTAssertEqual(integrityDetails(details, locale: Locale(identifier: "en")), [
            "array: [item, 2]",
            "bool: true",
            "null: null",
            "number: 30",
            "object: {a: false, z: null}",
            "string: captured"
        ])
    }

    func testIntegrityDetailsLocalizesPreciseUnsignedAndDecimalValues() throws {
        let details: [String: DecodedJSONValue] = try [
            "unsigned": .unsignedInteger(UInt64.max),
            "decimal": .decimal(XCTUnwrap(Decimal(string: "1234.5")))
        ]

        XCTAssertEqual(integrityDetails(details, locale: Locale(identifier: "en_US")), [
            "decimal: 1,234.5", "unsigned: 18,446,744,073,709,551,615"
        ])
        XCTAssertEqual(integrityDetails(details, locale: Locale(identifier: "de_DE")), [
            "decimal: 1.234,5", "unsigned: 18.446.744.073.709.551.615"
        ])
        XCTAssertEqual(integrityDetails(details, locale: Locale(identifier: "en_IN")), [
            "decimal: 1,234.5", "unsigned: 1,84,46,74,40,73,70,95,51,615"
        ])
    }

    func testIntegrityErrorMessageUsesVouchaAndGenericDescriptions() {
        XCTAssertEqual(
            integrityErrorMessage(VouchaError.forbidden(preconditionCode: nil)),
            "You don't have permission to do this."
        )
        XCTAssertEqual(
            integrityErrorMessage(NSError(domain: "IntegrityTests", code: 7, userInfo: [
                NSLocalizedDescriptionKey: "Request failed."
            ])),
            "Request failed."
        )
    }
}
