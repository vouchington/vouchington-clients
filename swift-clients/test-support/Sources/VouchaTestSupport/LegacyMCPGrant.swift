import Foundation

/// Wire format written by the retired browser OAuth client.
public enum LegacyMCPGrant {
    public static func key(account: String, issuer: String, resource: URL, client: URL) -> String {
        [account, issuer, resource.absoluteString, client.absoluteString]
            .map { "\($0.utf8.count):\($0)" }.joined()
    }

    public static func data(refreshToken: String) -> Data {
        Data("""
        {"access_token":"legacy","refresh_token":"\(refreshToken)","expires_in":3600,
         "scope":"mcp.user:read","token_type":"Bearer","acquired_at":12345}
        """.utf8)
    }
}
