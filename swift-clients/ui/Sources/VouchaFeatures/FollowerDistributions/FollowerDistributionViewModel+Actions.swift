import Foundation
import VouchaAPI
import VouchaCore

public extension FollowerDistributionViewModel {
    internal var trimmedNote: String? {
        let text = note.trimmingCharacters(in: .whitespacesAndNewlines)
        return text.isEmpty ? nil : text
    }

    internal var canWrite: Bool {
        currentUserId?.isEmpty == false && client.sessionEpoch == sessionEpoch
    }

    internal var noteFits: Bool {
        guard let trimmedNote else { return true }
        return trimmedNote.unicodeScalars.count <= (noteLimit ?? 0)
    }

    func share(withNote: Bool = false) async -> Bool {
        guard canWrite, !withNote || (trimmedNote != nil && noteFits) else { return false }
        guard !isSharing else { return false }
        let generation = contextGeneration
        let endpoint = target.shareEndpoint(note: withNote ? trimmedNote : nil)
        isSharing = true
        defer {
            if generation == contextGeneration {
                isSharing = false
            }
        }
        do {
            let result: FollowerDistributionAcceptedResponse = try await client.sendFollowerDistribution(
                endpoint,
                expectedSessionEpoch: sessionEpoch
            )
            guard generation == contextGeneration, canWrite else { return false }
            shareId = result.distributionId
            error = nil
            return true
        } catch {
            guard generation == contextGeneration, canWrite else { return false }
            recordSubmissionFailure(error)
            return false
        }
    }

    func withdraw() async -> Bool {
        guard let shareId, !shareId.isEmpty, !isSharing, canWrite else { return false }
        let generation = contextGeneration
        isSharing = true
        defer { if generation == contextGeneration { isSharing = false } }
        do {
            let _: EmptyResponse = try await client.sendFollowerDistribution(
                .deleteShare(distributionId: shareId),
                expectedSessionEpoch: sessionEpoch
            )
            guard generation == contextGeneration, canWrite else { return false }
            self.shareId = nil
            error = nil
            return true
        } catch {
            guard generation == contextGeneration, canWrite else { return false }
            recordSubmissionFailure(error)
            return false
        }
    }

    func send() async -> Bool {
        guard !isSending, canSend else { return false }
        let generation = contextGeneration
        isSending = true
        defer {
            if generation == contextGeneration {
                isSending = false
            }
        }
        do {
            let request: FollowerDistributionRequest = sendsToAllFollowers
                ? .allFollowers(note: trimmedNote)
                : try .init(selectedRecipientIds: selectedRecipientIds.sorted(), note: trimmedNote)
            let endpoint = target.sendEndpoint(request: request)
            let _: FollowerDistributionAcceptedResponse = try await client.sendFollowerDistribution(
                endpoint,
                expectedSessionEpoch: sessionEpoch
            )
            guard generation == contextGeneration, canWrite else { return false }
            error = nil
            return true
        } catch {
            guard generation == contextGeneration, canWrite else { return false }
            recordSubmissionFailure(error)
            return false
        }
    }

    func clearError() {
        error = nil
    }

    func vouchaError(_ error: Error) -> VouchaError {
        if let network = error as? URLError { return .network(network) }
        return (error as? VouchaError) ?? .api(statusCode: 0, preconditionCode: nil)
    }
}
