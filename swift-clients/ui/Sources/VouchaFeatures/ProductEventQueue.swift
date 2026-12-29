import Foundation
import VouchaAPI

@MainActor
final class ProductEventQueue {
    let client: APIClient?
    private let epoch: UInt64?
    private var active = true
    private(set) var pendingProductEvents: [ProductEvent] = []
    private(set) var productSignalTask: Task<Void, Never>?

    init(client: APIClient?) {
        self.client = client
        epoch = client?.sessionEpoch
    }

    func invalidate() {
        active = false
        productSignalTask?.cancel()
        pendingProductEvents.removeAll()
    }

    func enqueue(_ event: ProductEvent?) {
        guard let event, let client, let epoch, active,
              epoch == client.sessionEpoch, !client.globalPrivacyControlEnabled,
              pendingProductEvents.count < 100 else { return }
        pendingProductEvents.append(event)
        guard productSignalTask == nil else { return }
        productSignalTask = Task {
            defer {
                productSignalTask = nil
                pendingProductEvents.removeAll()
            }
            while !pendingProductEvents.isEmpty {
                // Coalesce interactions without delaying navigation or extending the window on every click.
                do { try await Task.sleep(for: .milliseconds(50)) } catch { return }
                guard active, !Task.isCancelled, !client.globalPrivacyControlEnabled,
                      epoch == client.sessionEpoch else { return }
                let batch = pendingProductEvents
                pendingProductEvents.removeAll()
                await sendEvents(batch, client: client, epoch: epoch)
            }
        }
    }

    private func sendEvents(_ events: [ProductEvent], client: APIClient, epoch: UInt64) async {
        await withTaskGroup(of: Void.self) { group in
            group.addTask {
                let _: EmptyResponse? = try? await client.send(.productEvents(events), expectedSessionEpoch: epoch)
            }
            group.addTask { try? await Task.sleep(for: .seconds(5)) }
            _ = await group.next()
            group.cancelAll()
        }
    }
}
