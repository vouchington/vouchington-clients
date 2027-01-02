import SwiftUI
import VouchaAPI
import VouchaDesignSystem
import VouchaLocalization
import VouchaModels

struct PersonalEvalControl: View {
    @Environment(\.locale) private var locale
    let client: APIClient
    let slug: String?
    @State private var presented = false

    var body: some View {
        Button(UiMessages.string(.extractedCommunitiesPersonalEvalsTitle, locale: locale)) { presented = true }
            .sheet(isPresented: $presented) {
                PersonalEvalSheet(model: PersonalEvalModel(client: client, slug: slug))
            }
    }
}

struct PersonalEvalSheet: View {
    @Environment(\.locale) var locale
    @Environment(\.dismiss) private var dismiss
    @State var model: PersonalEvalModel
    @State private var secret = ""
    @State private var provider = "openai"

    var body: some View {
        NavigationStack {
            ScrollView {
                VStack(alignment: .leading, spacing: Spacing.md) {
                    if model.busy { ProgressView() }
                    if let notice = model.notice { Text(copy(notice)) }
                    if let error = model.error { Text(copy(error)) }
                    if let queued = model.queued { runLabel(queued) }
                    if model.options != nil {
                        keyEditor
                        suiteEditor
                    }
                    ForEach(model.keys) { key in
                        Text(verbatim: UiMessages.string(.joined([
                            .externalProvider(key.provider), .protocolValue(key.lastFour)
                        ]), locale: locale))
                        Button(copy(.extractedCommunitiesPersonalEvalsRemove), role: .destructive) {
                            Task { await model.remove(key) }
                        }
                    }
                    if let options = model.options {
                        suiteList(options)
                        history(options.runs)
                    } else if model.keys.isEmpty, !model.busy, model.error == nil {
                        Text(copy(.nativeSwiftRouteSurfaceNoResults))
                    }
                    Button(copy(model.options == nil ? .moderationPenaltyReviewsRefresh
                            : .extractedCommunitiesPersonalEvalsNewest)) { Task { await model.refresh() } }
                }
                .disabled(model.busy || model.ended)
                .padding()
            }
            .navigationTitle(copy(.extractedCommunitiesPersonalEvalsTitle))
            .toolbar {
                Button(copy(.nativeSwiftCommonDone)) { dismiss() }
            }
        }
        .task { await model.refresh() }
        .onChange(of: model.ended, initial: true) { _, ended in if ended { dismiss() } }
        .onChange(of: model.options == nil) { _, missing in if missing { secret = "" } }
        .onDisappear {
            secret = ""
            model.end()
        }
    }

    func copy(_ key: UiMessageKey) -> String {
        UiMessages.string(key, locale: locale)
    }

    @ViewBuilder
    private var keyEditor: some View {
        Text(copy(.extractedCommunitiesPersonalEvalsDisclosure))
        Picker(copy(.extractedCommunitiesPersonalEvalsProvider), selection: $provider) {
            ForEach(["openai", "openrouter", "gemini"], id: \.self) { value in
                Text(verbatim: UiMessages.string(.externalProvider(value), locale: locale)).tag(value)
            }
        }
        .onChange(of: provider) { _, _ in secret = "" }
        SecureField(copy(.extractedCommunitiesPersonalEvalsKey), text: $secret)
        Button(copy(.extractedCommunitiesPersonalEvalsSave)) {
            let submitted = secret
            secret = ""
            Task { [provider] in await model.save(provider: provider, key: submitted) }
        }
        .disabled(!(12 ... 512).contains(secret.utf16.count))
    }

    @ViewBuilder
    private var suiteEditor: some View {
        CommunityRuleActionPicker(action: $model.action, identifier: "eval-rule-action")
        TextField(copy(.extractedCommunitiesPersonalEvalsRule), text: $model.rule, axis: .vertical)
        TextField(copy(.extractedCommunitiesPersonalEvalsSample), text: $model.sample, axis: .vertical)
        Toggle(copy(.extractedCommunitiesPersonalEvalsMatches), isOn: $model.matches)
        Button(copy(.extractedCommunitiesPersonalEvalsCreate)) { Task { await model.create() } }
            .disabled(!model.canCreate)
    }
}
