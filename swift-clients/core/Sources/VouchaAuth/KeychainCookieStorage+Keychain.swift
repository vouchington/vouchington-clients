import Foundation

#if canImport(Security)
    extension KeychainCookieStorage {
        public convenience init(
            serviceName: String = "ai.voucha", accessGroup: String? = nil,
            now: @escaping @Sendable () -> Date = { Date() }
        ) {
            self.init(serviceName: serviceName, accessGroup: accessGroup, backend: .security, now: now)
        }

        convenience init(
            serviceName: String,
            accessGroup: String?,
            backend: KeychainCookiePersistence.Backend,
            now: @escaping @Sendable () -> Date = { Date() }
        ) {
            let keychainKey = "\(serviceName).cookies"
            self.init(
                loadPersistedCookies: {
                    KeychainCookiePersistence.load(
                        serviceName: serviceName,
                        keychainKey: keychainKey,
                        accessGroup: accessGroup,
                        backend: backend, now: now
                    )
                },
                savePersistedCookies: {
                    KeychainCookiePersistence.save(
                        $0,
                        serviceName: serviceName,
                        keychainKey: keychainKey,
                        accessGroup: accessGroup,
                        backend: backend
                    )
                },
                deletePersistedCookies: {
                    KeychainCookiePersistence.delete(
                        serviceName: serviceName,
                        keychainKey: keychainKey,
                        accessGroup: accessGroup,
                        backend: backend
                    )
                },
                commitPersistedCookies: {
                    try KeychainCookiePersistence.saveChecked(
                        $0, serviceName: serviceName, keychainKey: keychainKey,
                        accessGroup: accessGroup, backend: backend
                    )
                },
                now: now
            )
        }
    }
#endif
