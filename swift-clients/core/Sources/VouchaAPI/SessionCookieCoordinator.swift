import Foundation
#if canImport(FoundationNetworking)
    import FoundationNetworking
#endif

/// Cookie stores with durable snapshots commit the entire snapshot before publishing it in memory.
public protocol TransactionalSessionCookieStorage: AnyObject {
    func replaceCookies(_ cookies: [HTTPCookie]) throws
}

/// Shared by every first-party API client using the same jar. Transport cookie handling is disabled.
final class SessionCookieCoordinator: @unchecked Sendable {
    struct Stamp: Equatable {
        let epoch: UInt64
        let revision: UInt64
        let credentialOwnership: UInt64
        var isRotation = false
        var authenticationOrder: UInt64?
    }

    private static let registryLock = NSLock()
    private final class WeakEntry {
        weak var value: SessionCookieCoordinator?
        init(_ value: SessionCookieCoordinator) {
            self.value = value
        }
    }

    private static var registry: [ObjectIdentifier: WeakEntry] = [:]
    let storage: HTTPCookieStorage
    let lock = NSRecursiveLock()
    var signingOut = false
    private(set) var epoch: UInt64 = 0 {
        didSet {
            for observer in epochObservers.values {
                Task { @MainActor in observer() }
            }
        }
    }

    var epochObservers: [UUID: @MainActor @Sendable () -> Void] = [:]
    private(set) var credentialOwnership: UInt64 = 0
    private(set) var revision: UInt64 = 0
    private(set) var authenticationOrder: UInt64 = 0
    private(set) var confirmedIdentityRevision: UInt64?
    var invalidationObservers: [UUID: @Sendable (UInt64, UInt64) -> Void] = [:]
    var rotation: (UUID, Task<SessionRotationResult, Error>)?

    static func shared(for storage: HTTPCookieStorage) -> SessionCookieCoordinator {
        registryLock.withLock {
            registry = registry.filter { $0.value.value != nil }
            let key = ObjectIdentifier(storage)
            if let existing = registry[key]?.value { return existing }
            let created = SessionCookieCoordinator(storage: storage)
            registry[key] = WeakEntry(created)
            return created
        }
    }

    private init(storage: HTTPCookieStorage) {
        self.storage = storage
    }

    var hasConfirmedIdentity: Bool {
        lock.withLock { confirmedIdentityRevision == revision }
    }

    var stamp: Stamp {
        lock.withLock { Stamp(epoch: epoch, revision: revision, credentialOwnership: credentialOwnership) }
    }

    func beginSignOut() {
        lock.withLock { signingOut = true }
    }

    func endSignOut() {
        lock.withLock { signingOut = false }
    }

    func tokens(for origin: URL, stamp: Stamp) throws -> [String: String] {
        try lock.withLock {
            try check(stamp)
            return Dictionary(
                (storage.cookies(for: origin) ?? []).filter { ["dt", "st"].contains($0.name) }
                    .map { ($0.name, $0.value) },
                uniquingKeysWith: { _, last in last }
            )
        }
    }

    /// Fences caller intent/publication without abandoning a credential replacement already in flight.
    @discardableResult
    func fenceRequests(forSignOut: Bool = false) -> UInt64 {
        lock.withLock {
            epoch &+= 1
            authenticationOrder &+= 1
            signOutFence = forSignOut ? (epoch, nil) : nil
            return epoch
        }
    }

    private var signOutFence: (epoch: UInt64, retainedAccount: String?)?

    func retainAccount(_ accountId: String, afterFailedSignOutAt expected: UInt64) {
        lock.withLock {
            guard epoch == expected, signOutFence?.epoch == expected else { return }
            signOutFence?.retainedAccount = accountId
        }
    }

    func readEpoch(accountId: String?, scope: (epoch: UInt64, credentialOwnership: UInt64)) -> UInt64? {
        lock.withLock {
            guard credentialOwnership == scope.credentialOwnership else { return nil }
            if let fence = signOutFence, fence.epoch == epoch {
                guard let accountId, accountId == fence.retainedAccount else { return nil }
                return epoch
            }
            return scope.epoch == epoch ? epoch : nil
        }
    }

    /// Only the cookie mutation implementation can create the committed-mutation proof.
    func completeCredentialMutation(_: CommittedCredentialMutation, preservingAuthentication: Bool) {
        lock.withLock {
            epoch &+= 1
            credentialOwnership &+= 1
            signOutFence = nil
            if !preservingAuthentication { authenticationOrder &+= 1 }
            confirmedIdentityRevision = nil
            rotation = nil
        }
    }

    func confirmRotation(authenticated: Bool) {
        lock.withLock {
            revision &+= 1
            confirmedIdentityRevision = authenticated ? revision : nil
        }
    }

    func check(_ stamp: Stamp) throws {
        try lock.withLock {
            // Implicit credential cleanup fences ordinary requests, while the latest
            // independent authentication remains eligible to establish replacement cookies.
            if stamp.isRotation {
                guard stamp.credentialOwnership == credentialOwnership else { throw CancellationError() }
            } else if let order = stamp.authenticationOrder {
                guard order == authenticationOrder else { throw CancellationError() }
            } else {
                guard epoch == stamp.epoch else { throw CancellationError() }
            }
        }
    }

    func prepare(
        _ request: URLRequest, origin: URL, establishingSession: Bool = false
    ) throws -> (URLRequest, Stamp) {
        try lock.withLock {
            guard !signingOut || request.url?.path == "/api/v1/auth/logout" else { throw CancellationError() }
            var request = request
            if let url = request.url, url.scheme == origin.scheme, url.host == origin.host,
               url.port == origin.port {
                let cookies = storage.cookies(for: url) ?? []
                request.setValue(HTTPCookie.requestHeaderFields(with: cookies)["Cookie"], forHTTPHeaderField: "Cookie")
            }
            request.httpShouldHandleCookies = false
            var stamp = Stamp(epoch: epoch, revision: revision, credentialOwnership: credentialOwnership)
            if establishingSession {
                authenticationOrder &+= 1
                stamp.authenticationOrder = authenticationOrder
            }
            return (request, stamp)
        }
    }

}

struct SessionRotationResult: @unchecked Sendable {
    let data: Data
    let response: URLResponse
}
