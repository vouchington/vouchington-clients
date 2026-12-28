@testable import VouchaModels

extension RssFeedItemURLModel {
    static func fixture(url: String) -> Self {
        .init(
            entityType: nil, id: nil, url: url, canonicalUrlId: nil,
            hostname: nil, pathname: nil, searchParams: nil
        )
    }
}
