import Foundation
import VouchaModels

public extension Endpoint {
    static func signInFactors(_ kind: SignInFactorKind, after: String?) -> Endpoint {
        var items = [URLQueryItem(name: "limit", value: "25")]
        if let after { items.append(.init(name: "after", value: after)) }
        return Endpoint(.GET, path: kind.path, queryItems: items)
    }

    static func removeSignInFactor(_ kind: SignInFactorKind, id: String, proof: String) -> Endpoint {
        Endpoint(.DELETE, path: "\(kind.path)/\(pathSegment(id))", body: ["re_auth_token": proof])
    }

    static func startAuthenticator(name: String?, proof: String) -> Endpoint {
        var body = ["re_auth_token": proof]
        body["name"] = name
        return Endpoint(.POST, path: SignInFactorKind.authenticator.path, body: body)
    }

    static func verifyAuthenticator(id: String, code: String, proof: String) -> Endpoint {
        Endpoint(.POST, path: "/api/v1/auth/totp/setup/verification", body: [
            "authenticator_id": id, "code": code, "re_auth_token": proof
        ])
    }
}

private extension SignInFactorKind {
    var path: String {
        switch self {
        case .passkey: "/api/v1/auth/passkeys"
        case .authenticator: "/api/v1/auth/totp"
        }
    }
}

private struct PasskeyRegistrationBody<Response: Encodable & Sendable>: Encodable {
    let name: String?
    let proof: String
    let response: Response

    private enum CodingKeys: String, CodingKey {
        case name
        case proof = "re_auth_token"
        case response
    }
}

public extension Endpoint {
    static var passkeyRegistrationOptions: Endpoint {
        Endpoint(.POST, path: "/api/v1/auth/passkeys/registration/options", body: [String: String]())
    }

    static func verifyPasskeyRegistration(
        name: String?, proof: String, response: some Encodable & Sendable
    ) -> Endpoint {
        Endpoint(
            .POST,
            path: "/api/v1/auth/passkeys/registration/verify",
            body: PasskeyRegistrationBody(name: name, proof: proof, response: response),
            bodyKeyEncodingStrategy: .useDefaultKeys
        )
    }
}
