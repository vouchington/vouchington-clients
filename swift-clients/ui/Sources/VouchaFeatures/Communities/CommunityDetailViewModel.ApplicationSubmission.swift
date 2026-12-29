import VouchaAPI
import VouchaCore
import VouchaLocalization
import VouchaModels

extension CommunityDetailViewModel {
    enum ApplicationSubmission { case idle, pending, accepted }

    func rejectChangedRecipient() {
        communityLoadRevision += 1
        applicationRecipientChanged = true
        // The reopen guidance says the application was not sent. Wait for the POST before showing it.
        switch applicationSubmission {
        case .pending:
            statusMessage = nil
            state = .loading
        case .accepted where !hasApplicationDraft:
            statusMessage = UiMessage(.nativeSwiftCommunityStatusApplicationSubmitted)
            state = .loaded
        default:
            statusMessage = nil
            state = .error(UiMessage(.extractedCommunitiesApplicationFormRecipientChanged))
        }
    }

    var hasApplicationDraft: Bool {
        !applicationMessage.isEmpty || !applicationAnswers.isEmpty
    }

    var canApply: Bool {
        applicationSubmission != .pending && !applicationRecipientChanged &&
            state != .loading && applicationRecipientID != nil
    }

    func apply() async {
        guard canApply, let id = applicationRecipientID,
              !id.isEmpty, applicationQuestions.allSatisfy({ $0.communityId == id }) else { return }
        guard hasRequiredApplicationAnswers else {
            state = .error(UiMessage(.nativeSwiftCommunityStatusApplicationAnswersMissing))
            return
        }
        applicationSubmission = .pending
        statusMessage = nil
        let success = await perform(
            .submitCommunityApplication(
                idOrSlug: slug,
                communityId: id,
                answers: applicationAnswerPayload,
                message: applicationMessage.trimmedOrNil
            ),
            success: UiMessage(.nativeSwiftCommunityStatusApplicationSubmitted)
        )
        applicationSubmission = success ? .accepted : .idle
        if success {
            applicationMessage = ""
            applicationAnswers = [:]
        }
        if applicationRecipientChanged { rejectChangedRecipient() }
    }
}
