import SwiftUI

/// A named recipient opens their profile; emails and deleted accounts are plain rows.
struct CommunityInviteRowView: View {
    let row: NativeRouteDestinationRow
    let onNavigate: (String) -> Void

    var body: some View {
        if let path = row.targetPath {
            Button {
                onNavigate(path)
            } label: {
                NativeSurfaceRow(row: row)
            }
            .buttonStyle(.plain)
        } else {
            NativeSurfaceRow(row: row)
        }
    }
}
