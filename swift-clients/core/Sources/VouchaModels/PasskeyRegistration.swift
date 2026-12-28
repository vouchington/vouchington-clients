public struct PasskeyRegistrationOptionsResponse: Codable, Sendable {
    public let options: PasskeyRegistrationOptions
}

/// WebAuthn options keep the browser field names even inside a native API response.
public struct PasskeyRegistrationOptions: Codable, Sendable {
    public struct RelyingParty: Codable, Sendable {
        public let id: String?
        public let name: String
    }

    public struct User: Codable, Sendable {
        public let displayName: String
        public let id: String
        public let name: String
    }

    public struct Parameter: Codable, Sendable {
        public let alg: Int
        public let type: String
    }

    public struct Descriptor: Codable, Sendable {
        public let id: String
        public let type: String
        public let transports: [String]?
    }

    public struct Selection: Codable, Sendable {
        public let authenticatorAttachment: String?
        public let requireResidentKey: Bool?
        public let residentKey: String?
        public let userVerification: String?
    }

    private enum CodingKeys: String, CodingKey {
        case relyingParty = "rp"
        case user, challenge, pubKeyCredParams, timeout, excludeCredentials, authenticatorSelection
        case attestation, attestationFormats, hints, extensions
    }

    public let relyingParty: RelyingParty
    public let user: User
    public let challenge: String
    public let pubKeyCredParams: [Parameter]
    public let timeout: Double?
    public let excludeCredentials: [Descriptor]?
    public let authenticatorSelection: Selection?
    public let attestation: String?
    public let attestationFormats: [String]?
    public let hints: [String]?
    public let extensions: DecodedJSONObject?
}

public struct PasskeyRegistrationVerification: Codable, Sendable {
    public let passkey: SignInFactor
}
