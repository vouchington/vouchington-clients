import SwiftUI
import VouchaAPI
import VouchaDesignSystem
import VouchaLocalization
import VouchaModels

struct CalibrationButton: View {
    let client: APIClient
    @Environment(\.locale) private var locale
    @State private var presented = false

    var body: some View {
        Button(UiMessages.string(.evalsEmbedding, locale: locale)) { presented = true }
            .sheet(isPresented: $presented) { CalibrationScreen(model: CalibrationModel(client: client)) }
    }
}

struct CalibrationScreen: View {
    @State var model: CalibrationModel
    @Environment(\.locale) private var locale
    @Environment(\.dismiss) private var dismiss

    var body: some View {
        NavigationStack {
            List {
                Picker(copy(.evalsEmbedding), selection: Binding(
                    get: { model.field }, set: { next in Task { await model.select(next) } }
                )) {
                    ForEach(CalibrationField.allCases, id: \.self) { field in
                        Text(copy(field.title)).tag(field)
                    }
                }
                if model.busy { ProgressView() }
                if let failure = model.failure {
                    if model.applyConflict { Text(copy(.evalsCalibrationRefreshSuggestion)) }
                    ErrorStateView(error: failure) { await model.perform(.report) }
                }
                if let report = model.report {
                    summary(report)
                    Button(copy(.evalsCalibrationSamplePairs)) { model.submit(.sample) }
                    ForEach(report.rows.filter { !$0.stale }) { pair in
                        pairView(pair)
                    }
                }
            }
            .disabled(model.busy)
            .navigationTitle(copy(.evalsEmbedding))
            .toolbar { Button(copy(.nativeSwiftCommonDone)) { dismiss() } }
        }
        .task { if model.report == nil { await model.perform(.report) } }
        .onDisappear { model.clear() }
    }

    @ViewBuilder
    private func summary(_ report: CalibrationReport) -> some View {
        LabeledContent(copy(.evalsCalibrationCurrentThreshold), value: number(report.current))
        LabeledContent(copy(.evalsPrecisionFloor), value: number(report.floor))
        if model.applied { Text(copy(.evalsThresholdApplied)) }
        if let point = model.suggestion, let precision = point.precision, let recall = point.recall {
            Text(copy(.evalsCalibrationSampleOnly))
            LabeledContent(copy(.evalsPrecision), value: number(precision.rate))
            LabeledContent(copy(.evalsRecall), value: number(recall.rate))
            if let threshold = model.confirmation {
                Text(copy(.evalsCalibrationApplyThreshold))
                Text(number(threshold))
                Button(copy(.nativeSwiftCommonConfirm)) { model.submit(.apply(threshold)) }
                Button(copy(.nativeSwiftCommonCancel)) { model.cancelConfirmation() }
            } else {
                let value = LabeledContent(copy(.evalsCalibrationSuggestedThreshold), value: number(point.threshold))
                if model.applicableThreshold != nil {
                    Button { model.requestConfirmation() } label: { value }
                } else {
                    value
                }
            }
        }
    }

    private func pairView(_ pair: CalibrationReport.Pair) -> some View {
        VStack(alignment: .leading) {
            Text(UiMessages.string(.userContent(pair.leftText), locale: locale))
            Text(UiMessages.string(.userContent(pair.rightText), locale: locale))
            HStack {
                ForEach(CalibrationLabel.allCases, id: \.self) { label in
                    Button(copy(label.title)) { model.submit(.label(pair.id, label)) }
                        .buttonStyle(.bordered)
                        .disabled(pair.label == label)
                }
            }
        }
    }

    private func number(_ value: Double) -> String {
        UiMessages.number(value, maximumFractionDigits: 6, locale: locale)
    }

    private func copy(_ key: UiMessageKey) -> String {
        UiMessages.string(key, locale: locale)
    }
}

private extension CalibrationLabel {
    var title: UiMessageKey {
        switch self {
        case .same: .evalsCalibrationSame
        case .different: .evalsCalibrationDifferent
        case .skip: .evalsCalibrationSkip
        }
    }
}

private extension CalibrationField {
    var title: UiMessageKey {
        switch self {
        case .story: .evalsStoryClustering
        case .topic: .evalsCalibrationTopicSearch
        case .spam: .evalsCalibrationSpamDuplicates
        case .ban: .evalsCalibrationBanEvasion
        case .search: .evalsCalibrationSearchRanking
        }
    }
}
