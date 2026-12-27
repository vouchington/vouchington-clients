import Foundation
import VouchaLocalization

public struct NativeSearchSection: Identifiable, Sendable {
    public let title: UiVerbatimText
    public let rows: [NativeRouteDestinationRow]

    var opensPublicList = false
    var detailDestination: NativeRouteDestinationIdentifier?

    func detailMatch(for row: NativeRouteDestinationRow) -> NativeRouteMatch? {
        guard let detailDestination, let path = row.targetPath,
              let route = NativeRouteCatalog.matchingRoute(for: path),
              route.entry.destinationIdentifier == detailDestination,
              route.match.queryItems.isEmpty,
              route.match.template == (detailDestination == .userProfile ? "/user/:idOrUsername" : "/source/:idOrSlug")
        else { return nil }
        return route.match
    }

    public var id: String {
        UiMessages.string(title, locale: .english)
    }
}
