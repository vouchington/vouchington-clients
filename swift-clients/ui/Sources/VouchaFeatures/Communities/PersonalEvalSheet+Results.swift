import SwiftUI
import VouchaAPI
import VouchaLocalization

extension PersonalEvalSheet {
    @ViewBuilder
    func suiteList(_ options: PersonalEvalOptions) -> some View {
        if model.suites.isEmpty { Text(copy(.extractedCommunitiesPersonalEvalsEmpty)) }
        ForEach(model.suites) { suite in
            Divider()
            Text(verbatim: UiMessages.string(.protocolValue(suite.id), locale: locale))
            if let preview = suite.preview {
                Text(verbatim: UiMessages.string(.userContent(preview), locale: locale))
            }
            Button(copy(.evalsCases)) { Task { await model.loadCases(suite.id) } }
            if model.selected == suite.id { cases(suite.id) }
            ForEach(model.keys.filter { $0.supports(suite) }) { key in
                if let name = options.models[key.provider] {
                    Text(verbatim: UiMessages.string(.joined([
                        .externalProvider(key.provider), .protocolValue(key.lastFour), .externalProvider(name)
                    ]), locale: locale))
                    if name != suite.production {
                        Text(UiMessages.string(.message(.extractedCommunitiesPersonalEvalsWarning, textParameters: [
                            "model": .externalProvider(name), "production": .externalProvider(suite.production)
                        ]), locale: locale))
                    }
                    Button(UiMessages.string(.message(
                        .extractedCommunitiesPersonalEvalsRun, textParameters: ["number": .protocolValue(suite.id)]
                    ), locale: locale)) { Task { await model.run(suite, with: key) } }
                }
            }
        }
        if model.next != nil {
            Button(copy(.extractedCommunitiesPersonalEvalsOlder)) { Task { await model.refresh(older: true) } }
        }
    }

    @ViewBuilder
    private func cases(_ id: String) -> some View {
        if model.cases.isEmpty { Text(copy(.evalsNoCasesYet)) }
        ForEach(model.cases) { item in
            Text(verbatim: UiMessages.string(.protocolValue(item.id), locale: locale))
            if item.sourceDeletedAt == nil, case let .string(body) = item.inputSnapshot["body"] {
                Text(verbatim: UiMessages.string(.userContent(body), locale: locale))
            }
            if let reason = item.skipReason {
                Text(copy(.evalsNotRunning))
                if reason == "rule_action_changed" { Text(copy(.evalsNotRunningRuleActionChanged)) }
                if reason == "source_deleted" { Text(copy(.evalsNotRunningSourceDeleted)) }
            }
        }
        if model.caseCursor != nil {
            Button(copy(.evalsOlderCases)) { Task { await model.loadCases(id, older: true) } }
        }
    }

    func runLabel(_ id: String) -> some View {
        Text(UiMessages.string(.message(
            .extractedCommunitiesPersonalEvalsRunId, textParameters: ["id": .protocolValue(id)]
        ), locale: locale))
    }

    @ViewBuilder
    func history(_ runs: [PersonalEvalRun]) -> some View {
        if !runs.isEmpty { Text(copy(.extractedCommunitiesPersonalEvalsHistory)) }
        ForEach(runs) { run in
            runLabel(run.id)
            Text(verbatim: UiMessages.string(.joined([.externalProvider(run.model), run.statusLabel]), locale: locale))
            Text(UiMessages.string(.message(
                .extractedCommunitiesPersonalEvalsTotals, textParameters: ["suite": .protocolValue(run.setId)],
                numberParameters: [
                    "passed": Double(run.passed),
                    "failed": Double(run.failed),
                    "errors": Double(run.errors)
                ]
            ), locale: locale))
        }
    }
}

private extension PersonalEvalRun {
    var statusLabel: UiVerbatimText {
        switch status {
        case "queued": .message(.extractedCommunitiesPersonalEvalsQueued)
        case "running": .message(.extractedCommunitiesPersonalEvalsRunning)
        case "completed": .message(.extractedCommunitiesPersonalEvalsCompleted)
        case "failed": .message(.extractedCommunitiesPersonalEvalsRunFailed)
        case "cancelled": .message(.extractedCommunitiesPersonalEvalsCancelled)
        default: .protocolValue(status)
        }
    }
}
