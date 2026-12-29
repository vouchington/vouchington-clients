public struct MFAPasskeyOptionsResponse: Codable, Sendable {
    public let options: ReAuthPasskeyOptions
}

public struct MFAPasskeyVerification: Codable, Sendable {
    public struct Member: Codable, Sendable {
        public let id: String
    }

    public let user: Member
    public let session: NativeSessionTokenPayload
    public let deviceToken: NativeSessionToken?
    public let sessionToken: NativeSessionToken?

    private enum CodingKeys: String, CodingKey {
        case user, session
        case deviceToken = "dt"
        case sessionToken = "st"
    }
}
