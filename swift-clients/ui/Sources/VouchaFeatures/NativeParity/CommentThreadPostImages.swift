import SwiftUI
import VouchaCore
import VouchaDesignSystem
import VouchaLocalization
import VouchaModels

struct CommentThreadPostImages: View {
    @Environment(\.locale) private var nativeUiLocale
    let images: [PostImagePlacement]
    let imageConfig: AppConfig

    var body: some View {
        VStack(alignment: .leading, spacing: Spacing.xs) {
            ForEach(images.indices, id: \.self) { index in
                let image = images[index]
                if let url = imageConfig.imageURL(
                    forPlacementId: image.placementId,
                    revision: image.placementRevision,
                    imageId: image.imageId,
                    width: 960
                ) {
                    AsyncImageView(urlString: url, baseURL: imageConfig.imageBaseURL, contentMode: .fit)
                        .frame(maxWidth: .infinity, minHeight: 180, maxHeight: 360)
                        .clipShape(RoundedRectangle(cornerRadius: 8))
                        .accessibilityLabel(UiMessages.string(
                            .nativeSwiftPresentationValuesImage,
                            locale: nativeUiLocale
                        ))
                } else {
                    Text(UiMessages.string(.nativeSwiftPresentationValuesImage, locale: nativeUiLocale))
                }
                if !image.caption.isEmpty {
                    Text(verbatim: UiMessages.string(.userContent(image.caption), locale: nativeUiLocale))
                        .foregroundStyle(.secondary)
                }
            }
        }
    }
}
