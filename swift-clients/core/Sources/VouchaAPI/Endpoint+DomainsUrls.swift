import Foundation
import VouchaModels

/// The backend expects `entityType` and `entityId` in camelCase while `APIClient` snake-cases
/// ordinary keyed bodies, so encode via literal dictionary keys.
struct ReportBody: Encodable {
    let entityType: String
    let entityId: String
    let reason: String
    let note: String?
    let deliveryId: String?
    let cfTurnstileResponse: String?

    func encode(to encoder: any Encoder) throws {
        var payload: [String: String] = [
            "entityType": entityType,
            "entityId": entityId,
            "reason": reason
        ]
        if let note {
            payload["note"] = note
        }
        if let deliveryId {
            payload["deliveryId"] = deliveryId
        }
        if let cfTurnstileResponse {
            payload["cf_turnstile_response"] = cfTurnstileResponse
        }
        var container = encoder.singleValueContainer()
        try container.encode(payload)
    }
}

public extension Endpoint {
    static func hostnames(query: String? = nil, limit: Int = 25, sort: String? = nil) -> Endpoint {
        var items: [URLQueryItem] = [.init(name: "limit", value: "\(limit)")]
        if let query {
            items.append(.init(name: "query", value: query))
        }
        if let sort {
            items.append(.init(name: "sort", value: sort))
        }
        return Endpoint(.GET, path: "/api/v1/hostnames", queryItems: items)
    }

    static func hostname(idOrHostname: String) -> Endpoint {
        Endpoint(.GET, path: "/api/v1/hostnames/\(pathSegment(idOrHostname))")
    }

    static func voteHostname(hostnameId: String, choice: ElectionVoteChoice) -> Endpoint {
        Endpoint(.PUT, path: "/api/v1/hostnames/\(pathSegment(hostnameId))/vote", body: ["choice": choice.rawValue])
    }

    static func clearHostnameVote(hostnameId: String) -> Endpoint {
        Endpoint(.DELETE, path: "/api/v1/hostnames/\(pathSegment(hostnameId))/vote")
    }

    static func report(
        entityType: String,
        entityId: String,
        reason: String,
        note: String? = nil,
        deliveryId: String? = nil,
        turnstileToken: String? = nil
    ) -> Endpoint {
        Endpoint(
            .POST,
            path: "/api/v1/reports",
            body: ReportBody(
                entityType: entityType,
                entityId: entityId,
                reason: reason,
                note: note,
                deliveryId: deliveryId,
                cfTurnstileResponse: turnstileToken
            )
        )
    }

    static func url(urlId: String) -> Endpoint {
        Endpoint(.GET, path: "/api/v1/urls/\(pathSegment(urlId))")
    }

    static func urlCrawls(urlId: String, after: String? = nil, limit: Int = 25) -> Endpoint {
        pagedGet(path: "/api/v1/urls/\(pathSegment(urlId))/crawls", after: after, limit: limit)
    }

    static func urlCrawl(urlId: String, crawlId: String) -> Endpoint {
        Endpoint(.GET, path: "/api/v1/urls/\(pathSegment(urlId))/crawls/\(pathSegment(crawlId))")
    }

    static func triggerUrlCrawl(urlId: String) -> Endpoint {
        Endpoint(.POST, path: "/api/v1/urls/\(pathSegment(urlId))/crawl")
    }
}
