#if canImport(Security)
    import Foundation
    import Security

    /// Removes legacy browser grants from the signed-out member’s Keychain.
    public actor KeychainMemberMCPOAuthTokenStore: MemberMCPOAuthAccountClearing {
        public enum Failure: Error { case keychain(OSStatus) }

        private let accessGroup: String?
        private let service = "ai.voucha.member-mcp-oauth"

        public init(accessGroup: String? = nil) {
            self.accessGroup = accessGroup
        }

        public func takeAccount(_ accountId: String) throws -> [MemberMCPOAuthStoredGrant] {
            var query = serviceQuery()
            query[kSecReturnAttributes] = true
            query[kSecReturnData] = true
            query[kSecMatchLimit] = kSecMatchLimitAll
            var result: CFTypeRef?
            let status = SecItemCopyMatching(query as CFDictionary, &result)
            if status == errSecItemNotFound { return [] }
            guard status == errSecSuccess, let records = result as? [[String: Any]] else {
                throw Failure.keychain(status == errSecSuccess ? errSecDecode : status)
            }
            let accountPrefix = Self.accountPrefix(for: accountId)
            var grants: [MemberMCPOAuthStoredGrant] = []
            for record in records {
                guard let key = record[kSecAttrAccount as String] as? String,
                      key.hasPrefix(accountPrefix) else { continue }
                if let scope = Self.scope(for: key, accountId: accountId),
                   let data = record[kSecValueData as String] as? Data,
                   let tokens = try? JSONDecoder().decode(MemberMCPOAuthTokens.self, from: data) {
                    grants.append(.init(scope: scope, tokens: tokens))
                }
                var deletion = serviceQuery()
                deletion[kSecAttrAccount] = key
                let deleted = SecItemDelete(deletion as CFDictionary)
                guard deleted == errSecSuccess || deleted == errSecItemNotFound else {
                    throw Failure.keychain(deleted)
                }
            }
            return grants
        }

        static func accountPrefix(for accountId: String) -> String {
            "\(accountId.utf8.count):\(accountId)"
        }

        static func scope(for key: String, accountId: String) -> MemberMCPOAuthTokenScope? {
            let prefix = accountPrefix(for: accountId)
            guard key.hasPrefix(prefix) else { return nil }
            let bytes = Array(key.utf8)
            var offset = prefix.utf8.count
            func nextPart() -> String? {
                guard let colon = bytes[offset...].firstIndex(of: 58),
                      let length = String(bytes: bytes[offset ..< colon], encoding: .utf8),
                      let count = Int(length),
                      count >= 0, count <= bytes.count - colon - 1 else { return nil }
                offset = colon + 1
                defer { offset += count }
                return String(bytes: bytes[offset ..< (offset + count)], encoding: .utf8)
            }
            guard let issuer = nextPart(), let resource = nextPart(), let clientId = nextPart(),
                  offset == bytes.count, let resourceURL = URL(string: resource),
                  let clientURL = URL(string: clientId) else { return nil }
            return .init(accountId: accountId, issuerIdentifier: issuer, resource: resourceURL, clientId: clientURL)
        }

        private func serviceQuery() -> [CFString: Any] {
            var query: [CFString: Any] = [
                kSecClass: kSecClassGenericPassword,
                kSecAttrService: service
            ]
            #if os(macOS)
                query[kSecUseDataProtectionKeychain] = true
            #endif
            if let accessGroup { query[kSecAttrAccessGroup] = accessGroup }
            return query
        }
    }
#endif
