import Foundation
#if !canImport(Darwin)
    import FoundationNetworking
#endif

public actor MemberMCPOAuthTokenClient {
    public enum Failure: Error, Sendable { case invalidResponse, httpStatus(Int) }

    private let revocationEndpoint: URL
    private let clientId: URL
    private let session: URLSession

    public init(
        metadata: MemberMCPOAuthMetadata,
        clientId: URL,
        resource: URL,
        protocolClasses: [AnyClass]? = nil
    ) throws {
        guard metadata.tokenEndpoint.scheme == "https", metadata.revocationEndpoint.scheme == "https",
              clientId.scheme == "https",
              resource.scheme == "https" else { throw Failure.invalidResponse }
        revocationEndpoint = metadata.revocationEndpoint
        self.clientId = clientId
        let config = URLSessionConfiguration.ephemeral
        config.httpCookieStorage = nil
        config.httpShouldSetCookies = false
        config.httpCookieAcceptPolicy = .never
        if let protocolClasses { config.protocolClasses = protocolClasses }
        session = URLSession(configuration: config, delegate: MCPNoRedirectDelegate.shared, delegateQueue: nil)
    }

    public func revoke(_ refreshToken: String) async throws {
        var form = URLComponents()
        form.queryItems = [
            URLQueryItem(name: "client_id", value: clientId.absoluteString),
            URLQueryItem(name: "token", value: refreshToken)
        ]
        guard let data = form.percentEncodedQuery?.replacingOccurrences(of: "+", with: "%2B")
            .data(using: .utf8) else { throw Failure.invalidResponse }
        var request = URLRequest(url: revocationEndpoint)
        request.httpMethod = "POST"
        request.setValue("application/x-www-form-urlencoded", forHTTPHeaderField: "Content-Type")
        request.httpBody = data
        let (_, response) = try await session.data(for: request)
        guard let http = response as? HTTPURLResponse else { throw Failure.invalidResponse }
        guard http.statusCode == 200 else { throw Failure.httpStatus(http.statusCode) }
    }
}
