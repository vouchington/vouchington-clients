import Foundation
import VouchaModels

private let reviewsPath = "/api/v1/admin/membership-stripe-purchase-collision-reviews"

private struct StripeCaseBody: Encodable {
    let amount: Money
    let stripePriceId: String
    let periodStartedAt: String
    let periodEndsAt: String
}

public extension Endpoint {
    static func stripeReviews(after: String? = nil) -> Endpoint {
        var query = [URLQueryItem(name: "limit", value: "25")]
        if let after { query.append(URLQueryItem(name: "after", value: after)) }
        return Endpoint(.GET, path: reviewsPath, queryItems: query)
    }

    static func stripeReview(_ id: String) -> Endpoint {
        Endpoint(.GET, path: "\(reviewsPath)/\(pathSegment(id))")
    }

    static func dismissStripeReview(_ id: String) -> Endpoint {
        Endpoint(.POST, path: "\(reviewsPath)/\(pathSegment(id))/disposition", body: [String: String]())
    }

    static func createStripeReversalCase(
        _ id: String, amount: Money, price: String, start: String, end: String
    ) -> Endpoint {
        Endpoint(
            .POST, path: "\(reviewsPath)/\(pathSegment(id))/disposition",
            body: StripeCaseBody(amount: amount, stripePriceId: price, periodStartedAt: start, periodEndsAt: end)
        )
    }
}
