import Foundation
#if !canImport(Darwin)
    import FoundationNetworking
#endif
import VouchaCore

public actor APIClient {
    private let config: AppConfig
    public nonisolated let imageBaseURL: URL
    let session: URLSession
    let cookieStorage: HTTPCookieStorage
    let persistCookies: (@Sendable () -> Void)?
    let now: @Sendable () -> Date
    let decoder: JSONDecoder
    let encoder: JSONEncoder
    let logger = VouchaLogger(category: "APIClient")
    public nonisolated let baseURL: URL
    var mutationChallengeHandler: (@Sendable () async throws -> String?)?
    private let signer: (any RequestSigning)?
    private let metadata: ClientMetadata
    let sessionBootstrapEnabled: Bool
    let cookieCoordinator: SessionCookieCoordinator
    let clearCookiesChecked: (@Sendable () throws -> Void)?
    let persistCookiesChecked: (@Sendable () throws -> Void)?

    /// Bootstrap defaults retain the legacy `protocolClasses` policy. When supplying a
    /// configuration with a custom test transport, explicitly pass `bootstrapSession: false`.
    /// Persistence callbacks can run on transport delegate queues. Their owner must serialize
    /// snapshot writes with durable sign-out clearing and fence subsequent callbacks.
    public init(
        config: AppConfig = .shared,
        cookieStorage: HTTPCookieStorage = .shared,
        protocolClasses: [AnyClass]? = nil,
        bootstrapSession: Bool? = nil,
        signer: (any RequestSigning)? = nil,
        metadata: ClientMetadata = ClientMetadata(platform: .macos, appVersion: "development"),
        pinningPolicy: PublicKeyPinningPolicy = .vouchaDefault,
        sessionConfiguration: URLSessionConfiguration? = nil,
        persistCookies: (@Sendable () -> Void)? = nil,
        persistCookiesChecked: (@Sendable () throws -> Void)? = nil,
        clearCookiesChecked: (@Sendable () throws -> Void)? = nil,
        now: @escaping @Sendable () -> Date = { Date() }
    ) {
        self.now = now
        self.signer = signer
        self.metadata = metadata
        imageBaseURL = config.imageBaseURL
        sessionBootstrapEnabled = bootstrapSession ?? (protocolClasses == nil)
        self.persistCookies = persistCookies
        self.persistCookiesChecked = persistCookiesChecked
        self.clearCookiesChecked = clearCookiesChecked
        self.config = config
        baseURL = config.baseURL
        let sessionConfig = Self.cookieSessionConfiguration(sessionConfiguration, cookieStorage: cookieStorage)
        guard let configuredCookies = sessionConfig.httpCookieStorage else {
            preconditionFailure("API session configuration requires an explicit cookie storage")
        }
        self.cookieStorage = configuredCookies
        cookieCoordinator = .shared(for: configuredCookies)
        // The coordinator owns cookie writes. FoundationNetworking can mutate a
        // configured jar despite disabled automatic-cookie flags, bypassing persistence.
        sessionConfig.httpCookieStorage = nil
        if let protocolClasses {
            sessionConfig.protocolClasses = protocolClasses
        }
        let configuredSession = Self.makeSession(
            configuration: sessionConfig,
            baseURL: config.baseURL,
            pinningPolicy: pinningPolicy
        )
        session = configuredSession
        decoder = Self.makeDecoder()
        encoder = Self.makeEncoder()
    }

    func applySigningIfNeeded(_ request: URLRequest, method: String) async -> URLRequest {
        guard let signer, let url = request.url else { return request }
        guard request.value(forHTTPHeaderField: RequestSignatureHeader.challengeId) == nil else { return request }
        guard let headers = try? await signer.signingHeaders(
            method: method,
            path: url.path(percentEncoded: true),
            body: request.httpBody
        )
        else { return request }
        var signed = request
        for (key, value) in headers {
            signed.setValue(value, forHTTPHeaderField: key)
        }
        return signed
    }

    private var normalizedBasePath: String {
        let components = URLComponents(url: config.baseURL, resolvingAgainstBaseURL: false)
        let path = components?.percentEncodedPath ?? config.baseURL.path
        return path.hasSuffix("/") ? String(path.dropLast()) : path
    }

    func buildRequest(_ endpoint: Endpoint) throws -> URLRequest {
        var components = URLComponents()
        components.scheme = config.baseURL.scheme
        components.host = config.baseURL.host
        components.port = config.baseURL.port
        components.percentEncodedPath = normalizedBasePath + percentEncodedEndpointPath(endpoint.path)
        if !endpoint.queryItems.isEmpty {
            components.queryItems = endpoint.queryItems
        }
        guard let url = components.url else {
            throw VouchaError.api(statusCode: 0, preconditionCode: "INVALID_URL")
        }
        var request = URLRequest(url: url)
        request.httpMethod = endpoint.method.rawValue
        request.setValue("application/json", forHTTPHeaderField: "Accept")
        if let body = endpoint.preEncodedJSONBody {
            request.httpBody = body
            request.setValue("application/json", forHTTPHeaderField: "Content-Type")
        } else if let body = endpoint.body {
            request.httpBody = try encodeBody(body, for: endpoint)
            request.setValue("application/json", forHTTPHeaderField: "Content-Type")
        }
        for (field, value) in endpoint.headers {
            request.setValue(value, forHTTPHeaderField: field)
        }
        request.setValue("swift", forHTTPHeaderField: "x-voucha-client")
        request.setValue(metadata.platform.rawValue, forHTTPHeaderField: "x-voucha-platform")
        request.setValue(metadata.appVersion, forHTTPHeaderField: "x-voucha-app-version")
        request.setValue(metadata.sdkVersion, forHTTPHeaderField: "x-voucha-sdk-version")
        return request
    }

}

extension APIClient {
    func validate(response: URLResponse, data: Data) throws {
        guard let http = response as? HTTPURLResponse else { return }
        let status = http.statusCode
        guard status >= 200, status < 300 else {
            let payload = APIErrorPayload.decode(from: data, logger: logger)
            let code = payload?.code
            if (status == 403 && code == "COMMUNITY_BAN_LIFT_ALL_FORBIDDEN")
                || (status == 409 && code == "COMMUNITY_BAN_LIFT_ALL_LIMIT_REACHED") {
                throw CommunityBanLiftFailure(statusCode: status, cap: payload?.cap)
            }
            if status == 422, code == "NAME_SEARCH_TOO_LONG", let limit = payload?.limit, limit > 0 {
                throw NameSearchLimitFailure(limit: limit)
            }
            try EmailCodeRecentlySent.check(response: http, code: code)
            try StructuredDataFieldFailure.check(statusCode: status, code: code, field: payload?.field)
            try DynamicConfigConflictFailure.check(statusCode: status, code: code, data: data)
            if status == 409, code == "MEMBERSHIP_GRANT_CONFLICT" {
                throw MembershipGrantConflict(details: payload?.grantDetails)
            }
            if status == 409 || status == 429, [
                "IDEMPOTENCY_KEY_REUSED",
                "CONTRIBUTION_ADMISSION_IN_PROGRESS",
                "CONTRIBUTION_QUOTA_EXCEEDED"
            ].contains(code) {
                throw ContributionAdmissionFailure(
                    statusCode: status,
                    code: code,
                    responseBody: data,
                    retryAfter: http.value(forHTTPHeaderField: "Retry-After").flatMap(TimeInterval.init)
                )
            }
            switch status {
            // MFA_REAUTH_REQUIRED on 401 is re-auth challenge expiry, not session expiry: keep the code.
            case 401 where code != VouchaError.mfaReauthRequired:
                try payload?.checkSignInChallenge(url: http.url, basePath: normalizedBasePath)
                throw VouchaError.unauthorized
            case 403: throw VouchaError.forbidden(preconditionCode: code)
            case 404: throw VouchaError.notFound
            default:
                if status < 500, let message = payload?.displayMessage {
                    throw VouchaError.apiMessage(statusCode: status, preconditionCode: code, message: message)
                }
                throw VouchaError.api(statusCode: status, preconditionCode: code)
            }
        }
    }

}

public extension APIClient {
    func send<T: Decodable>(_ endpoint: Endpoint) async throws -> T {
        try await send(endpoint, allowingStatusCodes: [])
    }

    func contributionStatus(action: String? = nil) async throws -> ContributionStatusResponse {
        try await send(.contributionStatus(action: action))
    }

    func send<T: Decodable>(
        _ endpoint: Endpoint,
        allowingStatusCodes allowedStatusCodes: Set<Int>
    ) async throws -> T {
        if endpoint.path != "/api/v1/session", endpoint.path != "/api/v1/auth/logout" {
            try await ensureSessionBootstrap()
        }
        let (data, response) = try await executeBuffered(endpoint)
        return try decodeResponse(data, response: response, allowingStatusCodes: allowedStatusCodes)
    }
}
