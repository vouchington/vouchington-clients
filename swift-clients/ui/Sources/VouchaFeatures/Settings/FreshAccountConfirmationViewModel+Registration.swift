import VouchaAPI
import VouchaAuth
import VouchaLocalization
import VouchaModels

public extension FreshAccountConfirmationViewModel {
    /// The platform supplies the registration ceremony. The proof stays local to this attempt.
    func registerPasskey(
        name: String?, expectedSessionEpoch: UInt64,
        create: @MainActor (PasskeyRegistrationOptions) async throws -> some Encodable & Sendable
    ) async throws -> SignInFactor {
        let client = service.client
        try Task.checkCancellation()
        guard client.sessionEpoch == expectedSessionEpoch, let owner = client.accountConfirmationContext() else {
            throw AccountConfirmationError.contextChanged
        }
        let proof = try await authorize(description: .extractedMyPasskeyManagerAddPasskeyFfc92f64)
        guard !proof.isEmpty else { throw AccountConfirmationError.invalidProof }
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
        let credential = try await create(result.options)
        try requireOwner()
        let verified: PasskeyRegistrationVerification = try await client.send(
            .verifyPasskeyRegistration(name: name, proof: proof, response: credential),
            expectedSessionEpoch: expectedSessionEpoch
        )
        // A successful verification can refresh cookies without changing the account epoch.
        try Task.checkCancellation()
        guard generation == attempt, client.sessionEpoch == expectedSessionEpoch else {
            throw AccountConfirmationError.contextChanged
        }
        return verified.passkey
    }
}
