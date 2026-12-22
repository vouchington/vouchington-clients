import Foundation
import VouchaAPI
import VouchaModels

@MainActor
extension PodcastPlaybackController {
    private struct PositionWrite {
        let task: Task<Void, Never>
        let generation: UInt64
    }

    func persistProgress(
        for item: RssFeedItem,
        completed: Bool,
        positionSeconds: Double
    ) async {
        guard let write = enqueuePositionWrite(
            for: item,
            completed: completed,
            positionSeconds: positionSeconds
        ) else { return }
        await finish(write)
    }

    func persistProgressInOperation(
        for item: RssFeedItem,
        completed: Bool,
        positionSeconds: Double
    ) {
        guard let write = enqueuePositionWrite(
            for: item,
            completed: completed,
            positionSeconds: positionSeconds
        ) else { return }
        let operationID = persistenceOperations.register()
        Task {
            defer { persistenceOperations.complete(operationID) }
            await finish(write)
        }
    }

    /// Synchronous so that the report's sequence and its place in the write chain are fixed in the
    /// same step as the caller's position capture. A queued write is dropped if the account changes.
    private func enqueuePositionWrite(
        for item: RssFeedItem,
        completed: Bool,
        positionSeconds: Double
    ) -> PositionWrite? {
        guard let accountId = sessionManager.currentUserId else { return nil }
        guard case .audio = item.playbackKind else { return nil }
        let completedDurationSeconds = effectiveDurationSeconds()
        let persistedCompleted = completed && completedDurationSeconds > 0
        let playbackPositionSeconds = persistedCompleted
            ? max(positionSeconds, completedDurationSeconds)
            : positionSeconds
        let report = playbackSession.nextReport()
        playbackPositionWriteGeneration &+= 1
        let previousWriteTask = playbackPositionWriteTask
        let writeTask = Task { [client, sessionManager, previousWriteTask] in
            await previousWriteTask?.value
            guard sessionManager.currentUserId == accountId else { return }
            do {
                let _: EmptyResponse = try await client.send(
                    .updatePodcastPlaybackPosition(
                        rssFeedItemId: item.id,
                        playbackSessionId: report.playbackSessionId,
                        sequence: report.sequence,
                        positionSeconds: playbackPositionSeconds,
                        completed: persistedCompleted
                    )
                )
            } catch {
                return
            }
        }
        playbackPositionWriteTask = writeTask
        return PositionWrite(task: writeTask, generation: playbackPositionWriteGeneration)
    }

    private func finish(_ write: PositionWrite) async {
        await write.task.value
        if playbackPositionWriteGeneration == write.generation {
            playbackPositionWriteTask = nil
        }
    }
}
