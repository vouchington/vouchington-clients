import Observation
import VouchaAPI
import VouchaCore
import VouchaLocalization

enum SlotChange: Equatable {
    case claim
    case release
    case move(String)

    var success: UiMessageKey {
        switch self {
        case .claim: .extractedCommunitiesClassifierSlotClaimed
        case .release: .extractedCommunitiesClassifierSlotReleased
        case .move: .extractedCommunitiesClassifierSlotMoved
        }
    }
}

extension CommunityClassifierSlot {
    var status: UiMessageKey {
        if active { return .extractedCommunitiesClassifierSlotActive }
        if !owned { return .extractedCommunitiesClassifierSlotPaused }
        return blockedReason == "limit_reached"
            ? .extractedCommunitiesClassifierSlotPausedAtLimit : .extractedCommunitiesClassifierSlotPausedOwned
    }

    var explanation: UiMessageKey? {
        switch blockedReason {
        case "membership_required": .extractedCommunitiesClassifierSlotMembership
        case "limit_reached" where !owned: .extractedCommunitiesClassifierSlotLimit
        case "already_active" where !owned: .extractedCommunitiesClassifierSlotCovered
        default: nil
        }
    }

    func permits(_ change: SlotChange) -> Bool {
        switch change {
        case .claim: canClaim
        case .release: canRelease
        case let .move(slug): canMove && moveSources.contains { $0.slug == slug }
        }
    }
}

@Observable
@MainActor
final class CommunityClassifierSlotModel {
    let client: APIClient
    let slug: String
    private let epoch: UInt64
    private var observation: SessionInvalidationObservation?
    private(set) var slot: CommunityClassifierSlot?
    private(set) var evalsEnabled = false
    private(set) var busy = false
    private(set) var notice: UiMessageKey?
    private(set) var readNotice: UiMessageKey?
    private(set) var sessionEnded = false
    var pending: SlotChange?

    init(client: APIClient, slug: String) {
        self.client = client
        self.slug = slug
        epoch = client.sessionEpoch
        observation = client.observeSessionEpochChanges { [weak self] in
            self?.clear()
            self?.sessionEnded = true
        }
        sessionEnded = epoch != client.sessionEpoch
    }

    private func clear() {
        evalsEnabled = false
        slot = nil
        pending = nil
        notice = nil
        readNotice = nil
    }

    func refresh() async {
        guard !busy, epoch == client.sessionEpoch else { return }
        busy = true
        let outcome = readNotice == nil ? nil : notice
        clear()
        defer { busy = false }
        await read()
        if readNotice != nil { notice = outcome }
    }

    private func read() async {
        do {
            let result: ClassifierSlotResponse = try await client.send(
                .communityClassifierSlot(idOrSlug: slug), expectedSessionEpoch: epoch
            )
            guard epoch == client.sessionEpoch else { return }
            evalsEnabled = result.personalEvalsEnabled == true
            slot = result.classifierSlot
            if slot == nil, !evalsEnabled { readNotice = .nativeSwiftRouteSurfaceNoResults }
        } catch {
            if epoch == client.sessionEpoch { readNotice = .extractedCommunitiesPersonalEvalsUnavailable }
        }
    }

    func save(_ change: SlotChange) async {
        guard !busy, epoch == client.sessionEpoch, slot?.permits(change) == true else { return }
        busy = true
        clear()
        defer { busy = false }
        let endpoint: Endpoint = switch change {
        case .claim: .claimClassifierSlot(idOrSlug: slug)
        case .release: .releaseClassifierSlot(idOrSlug: slug)
        case let .move(source): .claimClassifierSlot(idOrSlug: slug, fromCommunitySlug: source)
        }
        do {
            let _: ClassifierSlotResponse = try await client.send(endpoint, expectedSessionEpoch: epoch)
            guard epoch == client.sessionEpoch else { return }
            notice = change.success
        } catch {
            guard epoch == client.sessionEpoch else { return }
            notice = .extractedCommunitiesClassifierSlotFailed
        }
        await read()
    }
}
