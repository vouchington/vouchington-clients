#if canImport(AuthenticationServices)
    import AuthenticationServices
    import Foundation
    import VouchaCore
    import VouchaModels

    @MainActor
    @available(iOS 17.4, *)
    public final class PlatformPasskeyRegistration: NSObject, ASAuthorizationControllerDelegate,
        ASAuthorizationControllerPresentationContextProviding {
        private let anchor: @Sendable () -> ASPresentationAnchor
        private let present: @MainActor (PlatformPasskeyRegistration, ASAuthorizationController) -> Void
        private var continuation: CheckedContinuation<DecodedJSONObject, Error>?
        private var controller: ASAuthorizationController?

        public convenience init(anchor: ASPresentationAnchor) {
            self.init(anchor: { anchor }, present: { _, controller in controller.performRequests() })
        }

        init(
            anchor: @escaping @Sendable () -> ASPresentationAnchor,
            present: @escaping @MainActor (PlatformPasskeyRegistration, ASAuthorizationController) -> Void
        ) {
            self.anchor = anchor
            self.present = present
        }

        public func create(_ options: PasskeyRegistrationOptions) async throws -> DecodedJSONObject {
            try Task.checkCancellation()
            guard controller == nil else { throw AccountRegistrationError.inProgress }
            let request = try Self.request(options)
            let controller = ASAuthorizationController(authorizationRequests: [request])
            self.controller = controller
            controller.delegate = self
            controller.presentationContextProvider = self
            defer {
                controller.delegate = nil
                controller.presentationContextProvider = nil
                self.controller = nil
            }
            return try await withTaskCancellationHandler {
                try await withCheckedThrowingContinuation {
                    continuation = $0
                    present(self, controller)
                }
            } onCancel: {
                Task { @MainActor in
                    guard self.controller === controller else { return }
                    controller.cancel()
                    self.finish(.failure(CancellationError()))
                }
            }
        }

        static func request(
            _ options: PasskeyRegistrationOptions
        ) throws -> ASAuthorizationPlatformPublicKeyCredentialRegistrationRequest {
            guard let domain = options.relyingParty.id, domain == "voucha.ai",
                  options.pubKeyCredParams.contains(where: { $0.type == "public-key" && $0.alg == -7 }),
                  options.authenticatorSelection?.authenticatorAttachment != "cross-platform",
                  options.attestation == nil || options.attestation == "none",
                  !options.challenge.isEmpty, !options.user.id.isEmpty else {
                throw AccountRegistrationError.unsupportedOptions
            }
            let provider = ASAuthorizationPlatformPublicKeyCredentialProvider(relyingPartyIdentifier: domain)
            let request = try provider.createCredentialRegistrationRequest(
                challenge: Data(base64URLEncoded: options.challenge), name: options.user.name,
                userID: Data(base64URLEncoded: options.user.id)
            )
            request.displayName = options.user.displayName
            request.excludedCredentials = try options.excludeCredentials?.map {
                guard $0.type == "public-key", !$0.id.isEmpty else { throw AccountRegistrationError.unsupportedOptions }
                let credential = try Data(base64URLEncoded: $0.id)
                return ASAuthorizationPlatformPublicKeyCredentialDescriptor(credentialID: credential)
            }
            switch options.authenticatorSelection?.userVerification {
            case "required": request.userVerificationPreference = .required
            case "discouraged": request.userVerificationPreference = .discouraged
            default: request.userVerificationPreference = .preferred
            }
            return request
        }

        public nonisolated func presentationAnchor(for _: ASAuthorizationController) -> ASPresentationAnchor {
            anchor()
        }

        public nonisolated func authorizationController(
            controller: ASAuthorizationController, didCompleteWithAuthorization authorization: ASAuthorization
        ) {
            let credential = authorization.credential as? ASAuthorizationPlatformPublicKeyCredentialRegistration
            complete(controller, credential: credential)
        }

        nonisolated func complete(
            _ controller: ASAuthorizationController,
            credential: PlatformRegistrationCredential?
        ) {
            let result = Result {
                guard let credential else { throw AccountRegistrationError.invalidResponse }
                return try Self.response(
                    id: credential.credentialID,
                    attestation: credential.rawAttestationObject,
                    clientData: credential.rawClientDataJSON
                )
            }
            Task { @MainActor in
                guard self.controller === controller else { return }
                finish(result)
            }
        }

        nonisolated static func response(id: Data, attestation: Data?, clientData: Data) throws -> DecodedJSONObject {
            guard !id.isEmpty, let attestation, !attestation.isEmpty, !clientData.isEmpty else {
                throw AccountRegistrationError.invalidResponse
            }
            let identifier = DecodedJSONValue.string(id.base64URLEncodedString())
            return [
                "id": identifier, "rawId": identifier, "type": .string("public-key"),
                "clientExtensionResults": .object([:]),
                "response": .object([
                    "attestationObject": .string(attestation.base64URLEncodedString()),
                    "clientDataJSON": .string(clientData.base64URLEncodedString()),
                    "transports": .array([.string("internal")])
                ])
            ]
        }

        public nonisolated func authorizationController(
            controller: ASAuthorizationController, didCompleteWithError error: any Error
        ) {
            Task { @MainActor in
                guard self.controller === controller else { return }
                if (error as? ASAuthorizationError)?.code == .canceled {
                    finish(.failure(CancellationError()))
                } else {
                    finish(.failure(error))
                }
            }
        }

        private func finish(_ result: Result<DecodedJSONObject, Error>) {
            continuation?.resume(with: result)
            continuation = nil
        }
    }

    /// AuthenticationServices constructs the credential. Only the attested bytes cross this boundary.
    protocol PlatformRegistrationCredential {
        var credentialID: Data { get }
        var rawAttestationObject: Data? { get }
        var rawClientDataJSON: Data { get }
    }

    extension ASAuthorizationPlatformPublicKeyCredentialRegistration: PlatformRegistrationCredential {}

    enum AccountRegistrationError: Error {
        case inProgress, unsupportedOptions, invalidResponse
    }
#endif
