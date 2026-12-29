import Foundation
import VouchaAPI
import VouchaAuth
import VouchaLocalization
import VouchaModels

struct RegistrationConfirmation {
    let proof: String
    let epoch: UInt64
    let issued: Date
    let lifetime: TimeInterval

    func isCurrent(at date: Date, epoch: UInt64) -> Bool {
        self.epoch == epoch && (0 ..< lifetime).contains(date.timeIntervalSince(issued))
    }
}

public extension FreshAccountConfirmationViewModel {
    /// The platform supplies the registration ceremony. Only a cancelled platform prompt can leave a proof unused.
    func registerPasskey<Credential: Encodable & Sendable>(
        name: String?, expectedSessionEpoch: UInt64,
        create: @MainActor (PasskeyRegistrationOptions) async throws -> Credential
    ) async throws -> SignInFactor {
        let client = service.client
        try Task.checkCancellation()
        guard client.sessionEpoch == expectedSessionEpoch, let owner = client.accountConfirmationContext() else {
            throw AccountConfirmationError.contextChanged
        }
        let registration = try await registrationConfirmation(owner: owner, epoch: expectedSessionEpoch)
        let attempt = generation
        func requireOwner() throws {
            try Task.checkCancellation()
            guard generation == attempt, client.sessionEpoch == expectedSessionEpoch,
                  owner == client.accountConfirmationContext() else {
                throw AccountConfirmationError.contextChanged
            }
        }

        try requireOwner()
        let result: PasskeyRegistrationOptionsResponse = try await client.send(
            .passkeyRegistrationOptions, expectedSessionEpoch: expectedSessionEpoch
        )
        try requireOwner()
        if registration.lifetime > 0, !registration.isCurrent(at: now(), epoch: expectedSessionEpoch) {
            throw AccountConfirmationError.invalidProof
        }
        let credential: Credential
        do {
            credential = try await create(result.options)
        } catch is CancellationError {
            try requireOwner()
            if registration.isCurrent(at: now(), epoch: expectedSessionEpoch) {
                unusedRegistration = registration
            }
            throw CancellationError()
        }
        try requireOwner()
        if registration.lifetime > 0, !registration.isCurrent(at: now(), epoch: expectedSessionEpoch) {
            throw AccountConfirmationError.invalidProof
        }
        let verified: PasskeyRegistrationVerification = try await client.send(
            .verifyPasskeyRegistration(name: name, proof: registration.proof, response: credential),
            expectedSessionEpoch: expectedSessionEpoch
        )
        // A successful verification can refresh cookies without changing the account epoch.
        try Task.checkCancellation()
        guard generation == attempt, client.sessionEpoch == expectedSessionEpoch else {
            throw AccountConfirmationError.contextChanged
        }
        return verified.passkey
    }

    private func registrationConfirmation(
        owner: AccountConfirmationContext, epoch: UInt64
    ) async throws -> RegistrationConfirmation {
        let pending = unusedRegistration
        unusedRegistration = nil
        if let pending, context == owner, !isPresented, pending.isCurrent(at: now(), epoch: epoch) {
            generation = UUID()
            return pending
        }
        let proof = try await authorize(description: .extractedMyPasskeyManagerAddPasskeyFfc92f64)
        guard !proof.isEmpty, let verificationStarted else { throw AccountConfirmationError.invalidProof }
        return RegistrationConfirmation(
            proof: proof, epoch: epoch, issued: verificationStarted,
            lifetime: TimeInterval(max(0, methods?.proofTtlSeconds ?? 0))
        )
    }
}
