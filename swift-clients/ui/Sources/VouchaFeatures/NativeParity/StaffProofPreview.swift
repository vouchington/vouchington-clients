#if os(macOS)
    import CoreGraphics
    import Foundation
    import ImageIO
    import Observation

    /// Rasterize one page at a time. No export, links, scripts or external viewers.
    @MainActor
    @Observable
    final class StaffProofPreview {
        private let document: CGPDFDocument?
        let count: Int
        private(set) var page = 1
        private(set) var image: CGImage

        init(data: Data) throws {
            if data.starts(with: "%PDF-".utf8) {
                guard let provider = CGDataProvider(data: data as CFData),
                      let pdf = CGPDFDocument(provider), pdf.isUnlocked,
                      let rendered = Self.render(pdf, page: 1) else { throw CocoaError(.fileReadCorruptFile) }
                document = pdf
                count = pdf.numberOfPages
                image = rendered
            } else {
                let options: [CFString: Any] = [
                    kCGImageSourceThumbnailMaxPixelSize: 2_048,
                    kCGImageSourceCreateThumbnailFromImageAlways: true,
                    kCGImageSourceCreateThumbnailWithTransform: true,
                    kCGImageSourceShouldCache: false
                ]
                guard let source = CGImageSourceCreateWithData(data as CFData, nil),
                      let type = CGImageSourceGetType(source) as String?, ["public.jpeg", "public.png"].contains(type),
                      let rendered = CGImageSourceCreateThumbnailAtIndex(source, 0, options as CFDictionary)
                else { throw CocoaError(.fileReadCorruptFile) }
                document = nil
                count = 1
                image = rendered
            }
        }

        func show(_ number: Int) -> Bool {
            guard let document, (1 ... count).contains(number),
                  let rendered = Self.render(document, page: number) else { return false }
            image = rendered
            page = number
            return true
        }

        private static func render(_ document: CGPDFDocument, page number: Int) -> CGImage? {
            guard let page = document.page(at: number) else { return nil }
            let crop = page.getBoxRect(.cropBox)
            guard crop.width.isFinite, crop.height.isFinite, !crop.isEmpty else { return nil }
            let bounds = CGRect(x: 0, y: 0, width: 1_600, height: 1_600)
            guard let context = CGContext(
                data: nil, width: 1_600, height: 1_600, bitsPerComponent: 8, bytesPerRow: 0,
                space: CGColorSpaceCreateDeviceRGB(), bitmapInfo: CGImageAlphaInfo.noneSkipLast.rawValue
            ) else { return nil }
            context.setFillColor(gray: 1, alpha: 1)
            context.fill(bounds)
            context.concatenate(page.getDrawingTransform(.cropBox, rect: bounds, rotate: 0, preserveAspectRatio: true))
            context.drawPDFPage(page)
            return context.makeImage()
        }
    }
#endif
