import Foundation
@testable import VouchaFeatures

extension NativePostComposeViewModel {
    func uploadImages(from urls: [URL]) async {
        startImageUploadBatch(from: urls)
        await imageUploadTask?.value
    }
}
