import VouchaAPI
import VouchaModels

public extension FollowerDistributionViewModel {
    var canSend: Bool {
        canWrite && noteFits && (sendsToAllFollowers || (!selectedRecipientIds.isEmpty && selectionFitsRecipientLimit))
    }

    func canToggleRecipient(_ id: String) -> Bool {
        selectedRecipientIds.contains(id) || hasRecipientCapacity
    }

    /// Fetches the configured recipient cap. On failure the picker stays uncapped and the server's
    /// validation decides, so a stale hardcoded value never blocks a selection the server allows.
    /// A response that finishes after the sheet was reset or its context replaced is dropped.
    func loadRecipientLimit() async {
        limitLoadFailed = false
        recipientLimitGeneration += 1
        let generation = recipientLimitGeneration
        let limits: ContentLimitsResponse?
        do {
            limits = try await client.send(.contentLimits())
        } catch {
            limits = nil
        }
        guard generation == recipientLimitGeneration else { return }
        recipientLimit = limits?.followerDistributionRecipientsMax
        noteLimit = limits?.followerDistributionNoteMax
        limitLoadFailed = (noteLimit ?? 0) < 1
    }

    internal var hasRecipientCapacity: Bool {
        guard let recipientLimit else { return true }
        return selectedRecipientIds.count < recipientLimit
    }

    /// A selection made before the cap loaded can exceed it; Send stays disabled until it fits.
    internal var selectionFitsRecipientLimit: Bool {
        guard let recipientLimit else { return true }
        return selectedRecipientIds.count <= recipientLimit
    }
}
