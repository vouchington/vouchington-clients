import Foundation
import VouchaCore

public struct NameSearchLimitFailure: Error {
    public let limit: Int
}

public struct CommunityFeedLimitFailure: Error {
    public let limit: Int
}

struct APIErrorPayload: Decodable {
    let grantDetails: MembershipGrantConflict.Details?
    let code: String?
    let cap: Int?
    let limit: Int?
    let field: String?
    let retryAfterSeconds: Int?
    let nestedUserErrorText: String?
    let userErrorText: String?
    let message: String?
    let error: String?
    let detail: String?
    let title: String?
    let nestedErrorMessage: String?

    func checkLimits(status: Int, endpointPath: String?) throws {
        if (status == 403 && code == "COMMUNITY_BAN_LIFT_ALL_FORBIDDEN")
            || (status == 409 && code == "COMMUNITY_BAN_LIFT_ALL_LIMIT_REACHED") {
            throw CommunityBanLiftFailure(statusCode: status, cap: cap)
        }
        if status == 422, code == "community_list_feed_limit_reached",
           let endpointPath, endpointPath.hasPrefix("/api/v1/communities/"),
           endpointPath.hasSuffix("/list-items/rss-feeds"), let limit, limit > 0 {
            throw CommunityFeedLimitFailure(limit: limit)
        }
        if status == 422, endpointPath == "/api/v1/search", code == "NAME_SEARCH_TOO_LONG",
           let limit, limit > 0 {
            throw NameSearchLimitFailure(limit: limit)
        }
    }

    func checkSignInChallenge(url: URL?, basePath: String) throws {
        guard let code, let url,
              let path = URLComponents(url: url, resolvingAgainstBaseURL: false)?.percentEncodedPath,
              ["MFA_CODE_INVALID", "LOGIN_ATTEMPT_EXPIRED", "PASSKEY_VERIFICATION_FAILED"].contains(code),
              [
                  "/api/v1/auth/mfa/totp/verification",
                  "/api/v1/auth/mfa/passkeys/authentication/options",
                  "/api/v1/auth/mfa/passkeys/authentication/verification"
              ].contains(where: { basePath + $0 == path }) else { return }
        throw VouchaError.api(statusCode: 401, preconditionCode: code)
    }

    var displayMessage: String? {
        [
            userErrorText,
            message,
            error,
            nestedErrorMessage,
            detail,
            title
        ].compactMap { $0?.trimmingCharacters(in: .whitespacesAndNewlines) }
            .first { !$0.isEmpty }
    }

    static func decode(from data: Data, logger: VouchaLogger) -> APIErrorPayload? {
        guard !data.isEmpty else { return nil }
        let decoder = JSONDecoder()
        decoder.keyDecodingStrategy = .convertFromSnakeCase
        do {
            return try decoder.decode(APIErrorPayload.self, from: data)
        } catch {
            logger.debug("Failed to decode API error payload: \(error.localizedDescription)")
            return nil
        }
    }

    private enum CodingKeys: String, CodingKey {
        case details
        case code
        case cap
        case limit
        case field
        case retryAfterSeconds
        case userErrorText
        case message
        case error
        case detail
        case title
    }

    init(from decoder: Decoder) throws {
        let container = try decoder.container(keyedBy: CodingKeys.self)
        let nestedError = try? container.decode(APIErrorPayload.self, forKey: .error)
        grantDetails = (try? container.decode(MembershipGrantConflict.Details.self, forKey: .details))
            ?? nestedError?.grantDetails
        limit = (try? container.decode(Int.self, forKey: .limit)) ?? nestedError?.limit
        cap = try? container.decodeIfPresent(Int.self, forKey: .cap)
        code = container.decodeStringIfPresent(forKey: .code) ?? nestedError?.code
        field = container.decodeStringIfPresent(forKey: .field) ?? nestedError?.field
        retryAfterSeconds = (try? container.decode(Int.self, forKey: .retryAfterSeconds)) ?? nestedError?
            .retryAfterSeconds
        userErrorText = container.decodeStringIfPresent(forKey: .userErrorText)
        nestedUserErrorText = nestedError?.userErrorText
        message = container.decodeStringIfPresent(forKey: .message)
        error = container.decodeStringIfPresent(forKey: .error)
        detail = container.decodeStringIfPresent(forKey: .detail)
        title = container.decodeStringIfPresent(forKey: .title)
        nestedErrorMessage = nestedError?.displayMessage
    }
}

private extension KeyedDecodingContainer {
    func decodeStringIfPresent(forKey key: Key) -> String? {
        try? decodeIfPresent(String.self, forKey: key)
    }
}
