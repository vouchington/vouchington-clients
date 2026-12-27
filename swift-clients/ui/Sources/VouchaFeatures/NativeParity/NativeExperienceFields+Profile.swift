import SwiftUI
import VouchaDesignSystem
import VouchaLocalization

extension NativeExperienceFields {
    @ViewBuilder
    var subjectFields: some View {
        let state = viewModel.profileState
        if !state.subjects.isEmpty, viewModel.followUp == nil {
            let names = subjectNames
            Picker(label(.sharedExperienceTemplateFormSubject), selection: Binding(
                get: { viewModel.profileState.selectedId },
                set: { viewModel.selectSubject($0) }
            )) {
                Text(label(.sharedExperienceTemplateFormSelf)).tag(String?.none)
                ForEach(state.subjects, id: \.individualId) { member in
                    Text(verbatim: names[member.individualId] ?? label(.sharedExperienceTemplateFormHouseholdMember))
                        .tag(Optional.some(member.individualId))
                }
            }
        }
        if state.awaitingAccess {
            Text(label(.settingsHouseholdFinancialAccessExperienceNotAllowed))
        } else if state.loading {
            ProgressView(label(.sharedExperienceTemplateFormProfileLoading))
        } else if state.failed {
            Text(label(.sharedExperienceTemplateFormProfileLoadFailed)).foregroundStyle(Colors.negativeVote)
            Button(label(.sharedExperienceTemplateFormProfileRetry)) {
                Task { await viewModel.loadExperienceProfile() }
            }
        }
    }

    private var subjectNames: [String: String] {
        let options = viewModel.profileState.subjects
        let names = options.map { $0.name ?? label(.sharedExperienceTemplateFormHouseholdMember) }
        let counts = Dictionary(grouping: names + [label(.sharedExperienceTemplateFormSelf)], by: { $0 })
        var used = Set(counts.keys)
        var labels: [String: String] = [:]
        for (member, name) in zip(options, names) {
            var display = name
            if (counts[name]?.count ?? 0) > 1 {
                var number = 1
                repeat {
                    display = "\(name) (\(UiMessages.number(number, locale: nativeUiLocale)))"
                    number += 1
                } while !used.insert(display).inserted
            }
            labels[member.individualId] = display
        }
        return labels
    }

    @ViewBuilder
    var saveOptions: some View {
        let own = viewModel.profileState.selectedId == nil
        if viewModel.canSaveExperienceProfile {
            Toggle(
                label(own ? .sharedExperienceTemplateFormSaveProfile : .sharedExperienceTemplateFormSaveSubjectProfile),
                isOn: $viewModel.experience.saveProfile
            )
        }
        if viewModel.canSaveApproval {
            let rewards = viewModel.experience.topics.first?.type == "rewards_program_status"
            let card: UiMessageKey = own ? .sharedExperienceTemplateFormAddApprovedCard :
                .sharedExperienceTemplateFormAddSubjectApprovedCard
            let status: UiMessageKey = own ? .sharedExperienceTemplateFormAddApprovedRewardsStatus :
                .sharedExperienceTemplateFormAddSubjectApprovedRewardsStatus
            Toggle(label(rewards ? status : card), isOn: $viewModel.experience.saveApproval)
        }
    }
}
