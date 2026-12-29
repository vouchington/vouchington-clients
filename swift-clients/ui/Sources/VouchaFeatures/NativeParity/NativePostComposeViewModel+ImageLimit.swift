import VouchaAPI
import VouchaLocalization
import VouchaModels

extension NativePostComposeViewModel {
    /// Fetches both composer limits. On failure the composer stays uncapped and the server's
    /// validation decides. A response superseded by a newer load or by leaving the surface is dropped.
    func loadImageLimit() async {
        guard let client else { return }
        imageLimitGeneration += 1
        let generation = imageLimitGeneration
        let limits: ContentLimitsResponse?
        do {
            limits = try await client.send(.contentLimits())
        } catch {
            limits = nil
        }
        guard generation == imageLimitGeneration else { return }
        imageLimit = limits?.postImagesMax
        markdownLimit = limits?.postMarkdownMaxLength
    }

    var markdownWarning: UiMessage? {
        guard let markdownLimit, markdownLimit > 0, bodyText.unicodeScalars.count > markdownLimit else { return nil }
        return UiMessage(.sharedCharacterLimit, numberParameters: ["max": Double(markdownLimit)])
    }

    /// Only shown when the local cap blocks an upload, so `imageLimit` is set in practice.
    var imageLimitReachedMessage: UiVerbatimText {
        .app(UiMessage(.sharedPostImageLimitMax, numberParameters: ["max": Double(imageLimit ?? images.count)]))
    }
}
