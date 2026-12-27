import Foundation
import VouchaAPI
import VouchaLocalization
import VouchaModels

struct ExperienceProfileState {
    let activation = UUID()
    var subjects: [ExperienceSubjectOption] = []
    var selectedId: String?
    var profile: ExperienceFinancialProfile?
    var generation = 0
    var didLoadSubjects = false
    var loading = false
    var failed = false
    var ready = false

    var awaitingAccess: Bool {
        subjects.first { $0.individualId == selectedId }?.awaitingFinancialAccess == true
    }
}

struct ExperienceProfileWrite {
    let changes: [String: CreatePostJSONValue]?
    let approval: Bool

    func save(client: APIClient, epoch: UInt64, postId: String) async -> [UiMessageKey] {
        var failures: [UiMessageKey] = []
        if let changes {
            do {
                let _: ExperienceProfileResponse = try await client.send(
                    .updateExperienceProfile(postId: postId, changes: changes), expectedSessionEpoch: epoch
                )
            } catch {
                failures.append(.extractedActionsThePostWasSavedTheFinancialEc6289ad)
            }
        }
        if approval {
            do {
                let _: [String: String] = try await client.send(
                    .saveApprovedExperience(postId: postId), expectedSessionEpoch: epoch
                )
            } catch {
                failures.append(.extractedActionsThePostWasSavedTheCardAbfaafff)
            }
        }
        return failures
    }
}

extension NativePostComposeViewModel {
    var canSaveExperienceProfile: Bool {
        postType == .experience && submittedExperienceTemplateKey?.takesFinancialFields == true
            && profileState.ready && !profileState.awaitingAccess && client?.sessionEpoch == composeEpoch
    }

    var canSaveApproval: Bool {
        canSaveExperienceProfile && submittedExperienceTemplateKey == .creditCard && experience.isApprovedApplication
    }

    var profileWrite: ExperienceProfileWrite? {
        guard canSaveExperienceProfile, let template = submittedExperienceTemplateKey else { return nil }
        let changes = experience.saveProfile
            ? try? experience.finances.profileChanges(template: template, previous: profileState.profile)
            : nil
        return ExperienceProfileWrite(changes: changes, approval: canSaveApproval && experience.saveApproval)
    }

    func selectSubject(_ id: String?) {
        guard followUp == nil, id != profileState.selectedId,
              id == nil || profileState.subjects.contains(where: { $0.individualId == id }) else { return }
        profileState.generation += 1
        profileState.selectedId = id
        profileState.profile = nil
        profileState.ready = false
        profileState.failed = false
        profileState.loading = false
        experience = ExperienceDraft(topics: experience.topics)
    }

    func loadExperienceProfile() async {
        guard let client, let composeEpoch, client.sessionEpoch == composeEpoch, hasExperienceAccount,
              !profileState.ready, !profileState.awaitingAccess else { return }
        profileState.generation += 1
        let generation = profileState.generation
        let subject = profileState.selectedId
        func current() -> Bool {
            generation == profileState.generation && client.sessionEpoch == composeEpoch && !Task.isCancelled
        }
        profileState.loading = true
        profileState.failed = false
        defer {
            if generation == profileState.generation { profileState.loading = false }
        }
        do {
            if !profileState.didLoadSubjects {
                let response: Page<ExperienceSubjectOption> = try await client.send(
                    .experienceSubjects(), expectedSessionEpoch: composeEpoch
                )
                guard current() else { return }
                profileState.subjects = response.results
                profileState.didLoadSubjects = true
            }
            guard !profileState.awaitingAccess else { return }
            let response: ExperienceProfileResponse = try await client.send(
                .experienceProfile(subjectId: subject), expectedSessionEpoch: composeEpoch
            )
            guard current() else { return }
            if let subject, let loaded = response.financialProfile, loaded.individualId != subject {
                profileState.failed = true
                return
            }
            profileState.profile = response.financialProfile
            profileState.ready = true
            experience.finances.prefill(response.financialProfile, template: submittedExperienceTemplateKey)
        } catch {
            if current() { profileState.failed = true }
        }
    }

    func resetExperience() {
        topicSearch = ExperienceTopicSearch()
        experience = ExperienceDraft()
        profileState = ExperienceProfileState(
            selectedId: followUp?.subjectIndividualId, generation: profileState.generation + 1
        )
    }
}
