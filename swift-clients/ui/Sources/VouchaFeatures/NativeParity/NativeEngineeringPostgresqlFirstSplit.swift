import SwiftUI
import VouchaAPI
import VouchaLocalization

enum FirstSplitStatus: Equatable {
    case unavailable
    case available
    case pending
    case refused
    case belowMinimum(String, Int)
}

private extension EngineeringPartitionTable {
    var isDefaultOnly: Bool {
        partitionCount == 1 && partitions.count == 1 && partitions.first?.bound == "DEFAULT"
    }
}

extension NativeEngineeringPostgresqlViewModel {
    func reconcileFirstSplits() {
        for table in partitions?.tables ?? [] {
            guard let name = table.splitOperator, let family = FirstSplitFamily(rawValue: name) else { continue }
            if table.firstSplitPending == true || table.splitRefusal != nil || !table.isDefaultOnly {
                requestedSplits.remove(family)
            }
        }
    }

    func endPartitionVisit() {
        cancelRangeOperation()
        guard !requestedSplits.isEmpty else { return }
        requestedSplits.removeAll()
        partitions = nil
        rangeQueued = false
    }

    func firstSplitStatus(_ family: FirstSplitFamily) -> FirstSplitStatus {
        let peers = partitions?.tables.filter { $0.splitOperator == family.rawValue } ?? []
        guard !peers.isEmpty else { return .unavailable }
        if peers.contains(where: { $0.splitRefusal != nil }) { return .refused }
        if peers.contains(where: { $0.firstSplitPending == true }) { return .pending }
        guard peers.allSatisfy(\.isDefaultOnly) else { return .unavailable }
        if requestedSplits.contains(family) { return .pending }
        for table in peers {
            guard let rows = table.estimatedRows, let minimum = table.minimumSplitRows else { return .unavailable }
            if rows < minimum { return .belowMinimum(table.name, minimum) }
        }
        return .available
    }

    func prepareFirstSplit(_ family: FirstSplitFamily) {
        guard case .loaded = state, canPrepareRange, firstSplitStatus(family) == .available else { return }
        rangeQueued = false
        rangeError = nil
        rangeConfirmation = .init(family: family, type: .createPartitions, range: nil)
        actionLoadingKeys.insert("partition-range")
    }
}

extension NativeEngineeringPostgresqlRangeSection {
    @ViewBuilder
    func firstSplitControls(_ family: FirstSplitFamily) -> some View {
        let status = viewModel.firstSplitStatus(family)
        if status != .unavailable {
            ForEach(viewModel.partitions?.tables.filter { $0.splitOperator == family.rawValue } ?? []) { table in
                Text(UiMessages.string(.verbatim(table.name), locale: nativeUiLocale))
                    .font(.caption)
            }
            switch status {
            case .pending:
                Text(UiMessages.string(.nativeTaxonomyDataRequestProcessing, locale: nativeUiLocale))
            case .refused:
                Text(UiMessages.string(.adminPostgresqlSplitValidationTimeout, locale: nativeUiLocale))
            case let .belowMinimum(table, minimum):
                Text(UiMessages.string(
                    .adminPostgresqlBelowMinimum,
                    parameters: [
                        "table": table,
                        "minimum": UiMessages.number(minimum, locale: nativeUiLocale)
                    ],
                    locale: nativeUiLocale
                ))
            case .available:
                Button(UiMessages.string(.adminPostgresqlSplitFutureWrites, locale: nativeUiLocale)) {
                    viewModel.prepareFirstSplit(family)
                }
                .disabled(!viewModel.canPrepareRange)
            case .unavailable:
                EmptyView()
            }
        }
    }
}
