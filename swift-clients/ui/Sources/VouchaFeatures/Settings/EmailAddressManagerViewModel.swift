import Observation
import VouchaAPI
import VouchaAuth
import VouchaCore
import VouchaLocalization
import VouchaModels

public enum EmailAddressManagerPhase: Equatable, Sendable {
    case enterEmail
    case enterCode
    case verified
}

@Observable
@MainActor
public final class EmailAddressManagerViewModel {
    var pagination = CursorPaginationState<EmailAddress>()
    public var emailAddresses: [EmailAddress] {
        pagination.items
    }

    public var emailAddress = ""
    public var verificationCode = ""
    public internal(set) var phase: EmailAddressManagerPhase = .enterEmail
    public internal(set) var isLoading = false
    public internal(set) var errorMessage: UiVerbatimText?
    public internal(set) var statusMessage: UiMessage?
    let freshConfirmation: FreshAccountConfirmationViewModel
    private let client: APIClient

    public init(
        client: APIClient,
        broker: NativeOAuthAuthorizationCoordinator? = nil,
        googleAssertion: (any FreshProviderAssertion)? = nil
    ) {
        freshConfirmation = FreshAccountConfirmationViewModel(
            client: client,
            broker: broker,
            googleAssertion: googleAssertion
        )
        self.client = client
    }

    public func load() async {
        await perform {
            let response: EmailAddressListResponse = try await client.send(.myEmailAddresses())
            pagination.reset(items: response.results)
            pagination.restoreContinuation(
                endCursor: response.pageInfo.endCursor,
                hasMore: response.pageInfo.hasNextPage
            )
        }
    }

    public func requestVerification() async {
        await perform {
            let address = emailAddress
            let proof = try await freshConfirmation.authorize()
            let response: EmailAddressVerificationRequestResponse = try await client.send(
                .requestMyEmailAddressVerification(emailAddress: address, reAuthToken: proof)
            )
            emailAddress = response.emailAddress
            verificationCode = ""
            phase = .enterCode
            statusMessage = UiMessage(.nativeSwiftSettingsVerificationCodeSent)
        }
    }

    public var canVerifyCode: Bool {
        EmailVerificationCode.normalized(verificationCode) != nil && !isLoading
    }

    public func verify() async {
        guard !isLoading, let normalized = EmailVerificationCode.normalized(verificationCode) else { return }
        verificationCode = normalized
        await perform {
            let address = emailAddress
            let code = verificationCode
            let proof = try await freshConfirmation.authorize()
            let response: EmailAddressListResponse = try await client.send(
                .verifyMyEmailAddress(emailAddress: address, token: code, reAuthToken: proof)
            )
            pagination.reset(items: response.results)
            pagination.restoreContinuation(
                endCursor: response.pageInfo.endCursor,
                hasMore: response.pageInfo.hasNextPage
            )
            phase = .verified
            statusMessage = UiMessage(.nativeSwiftSettingsEmailVerifiedRetry)
        }
    }

    public func startAnotherAddress() {
        emailAddress = ""
        verificationCode = ""
        phase = .enterEmail
        errorMessage = nil
        statusMessage = nil
    }

    public func loadMore() async {
        guard let request = pagination.beginNextPage() else { return }
        do {
            let response: EmailAddressListResponse = try await client.send(
                .myEmailAddresses(after: request.cursor)
            )
            pagination.complete(
                request,
                items: response.results,
                endCursor: response.pageInfo.endCursor,
                hasNextPage: response.pageInfo.hasNextPage
            )
        } catch is CancellationError {
            pagination.cancel(request)
        } catch let error as VouchaError {
            if Task.isCancelled {
                pagination.cancel(request)
                return
            }
            pagination.fail(request, error: error)
        } catch {
            if Task.isCancelled {
                pagination.cancel(request)
                return
            }
            pagination.fail(request, error: .unexpected(error.localizedDescription))
        }
    }

    private func perform(_ operation: () async throws -> Void) async {
        guard !isLoading else { return }
        isLoading = true
        errorMessage = nil
        defer { isLoading = false }
        do {
            try await operation()
        } catch is CancellationError {
            return
        } catch let error as VouchaError {
            if Task.isCancelled {
                return
            }
            if error.apiCode == "EMAIL_ADDRESS_LIMIT_REACHED" {
                errorMessage = .message(.settingsEmailLimit)
            } else {
                errorMessage = .verbatim(error.errorDescription ?? "")
            }
        } catch {
            if Task.isCancelled {
                return
            }
            errorMessage = .verbatim(error.localizedDescription)
        }
    }
}
