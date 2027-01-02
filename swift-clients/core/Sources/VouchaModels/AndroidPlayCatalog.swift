import Foundation

// periphery:ignore - AndroidPlayRestore consumes this in the Android target outside the macOS index.
public struct AndroidPlayCatalog: Equatable, Sendable {
    public struct Plan: Encodable, Equatable, Sendable {
        public let application: String
        public let environment: String
        public let product: String
        public let basePlan: String
    }

    public let plans: [Plan]

    public init?(_ products: [MembershipCatalogProduct]) {
        let providers = products.flatMap(\.providers).filter {
            $0.provider == "google_play" && $0.applicationId == NativeMembershipCatalog.androidApplication
        }
        guard !providers.isEmpty else { return nil }
        var rows: [Plan] = []
        for provider in providers {
            guard provider.environment == "test", !provider.productId.isEmpty,
                  let base = provider.basePlanId, !base.isEmpty else { return nil }
            rows.append(Plan(
                application: provider.applicationId, environment: provider.environment,
                product: provider.productId, basePlan: base
            ))
        }
        plans = rows
    }

    public enum Status: String, Decodable, Sendable {
        case pending = "PENDING", finishing = "FINISHING", purchased = "PURCHASED"
    }

    public struct Row: Decodable, Sendable {
        public let token: String
        public let status: Status
    }

    public func encodedPlans() throws -> String {
        guard let text = try String(data: JSONEncoder().encode(plans), encoding: .utf8) else {
            throw MembershipPurchaseError.unexpectedResponse
        }
        return text
    }

    public static func observations(from response: String) throws -> [Row] {
        try JSONDecoder().decode([Row].self, from: Data(response.utf8))
    }
}
