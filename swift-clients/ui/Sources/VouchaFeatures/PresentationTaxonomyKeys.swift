import VouchaLocalization
import VouchaModels

extension ListVisibility {
    var titleKey: UiMessageKey {
        switch self {
        case .private: .nativeTaxonomyListsPrivate
        case .unlisted: .nativeTaxonomyListsUnlisted
        case .public: .nativeTaxonomyListsPublic
        }
    }
}

extension PostType {
    var protocolValue: String {
        rawValue
    }
}

extension CommunityVisibility {
    var titleKey: UiMessageKey {
        switch self {
        case .public: .nativeTaxonomyListsPublic
        case .private: .nativeTaxonomyListsPrivate
        }
    }
}

extension CommunityMemberRosterVisibility {
    var titleKey: UiMessageKey {
        switch self {
        case .public: .nativeTaxonomyListsPublic
        case .users: .nativeTaxonomyCommunityUsers
        case .members: .nativeTaxonomyCommunityMembers
        case .moderators: .nativeTaxonomyCommunityModerators
        }
    }
}

extension CommunityListType {
    var titleKey: UiMessageKey {
        switch self {
        case .follow: .nativeTaxonomyCommunityFollow
        case .mute: .nativeTaxonomyCommunityMute
        }
    }
}

extension CommunityRestrictionType {
    var titleKey: UiMessageKey {
        switch self {
        case .requirePostApproval: .nativeTaxonomyCommunityRequirePostApproval
        case .noNewMemberPosts: .nativeTaxonomyCommunityNoNewMemberPosts
        case .noLinks: .nativeTaxonomyCommunityNoLinks
        case .approvedMembersOnly: .nativeTaxonomyCommunityApprovedMembersOnly
        }
    }
}

extension CommunityAutomodActionCurrentState {
    /// A state this build does not know is shown under its raw value.
    var nativeTitle: UiVerbatimText {
        switch self {
        case .rejected: .message(.nativeTaxonomyModerationRejected)
        case .inReview: .message(.nativeTaxonomyModerationInReview)
        case .unpublished: .message(.nativeTaxonomyModerationUnpublished)
        case .held: .message(.extractedCommunitiesCommunityAutomodReviewActionWaitingForApproval9e3b7c25)
        case .approved: .message(.extractedCommunitiesCommunityAutomodReviewActionApprovedByAutomod2c7f4b91)
        default: .protocolValue(rawValue)
        }
    }
}

extension ExperienceTemplateKey {
    var titleKey: UiMessageKey {
        switch self {
        case .creditCard: .nativeTaxonomyDataPointCreditCard
        case .bankAccount: .nativeTaxonomyDataPointBankAccount
        case .airlineLoyalty: .sharedExperienceTemplateAirlineLoyalty
        case .university: .sharedExperienceTemplateUniversity
        case .employer: .sharedExperienceTemplateEmployer
        case .citizenshipVisa: .sharedExperienceTemplateCitizenshipVisa
        case .propertyManagement: .sharedExperienceTemplatePropertyManagement
        }
    }
}

extension DataRequestStatus {
    var titleKey: UiMessageKey {
        switch self {
        case .pending: .nativeTaxonomyModerationPending
        case .processing: .nativeTaxonomyDataRequestProcessing
        case .ready: .nativeTaxonomyDataRequestReady
        case .failed: .nativeTaxonomyDataRequestFailed
        case .expired: .nativeTaxonomyDataRequestExpired
        }
    }
}

extension ModerationAppealStatus {
    var titleKey: UiMessageKey {
        switch self {
        case .pending: .nativeTaxonomyModerationPending
        case .dismissed: .nativeTaxonomyModerationDismissed
        case .resolved: .nativeTaxonomyModerationResolved
        }
    }
}

extension ModerationDisputeStatus {
    var titleKey: UiMessageKey {
        switch self {
        case .pending: .nativeTaxonomyModerationPending
        case .dismissed: .nativeTaxonomyModerationDismissed
        case .resolved: .nativeTaxonomyModerationResolved
        }
    }
}

extension ReviewDisputeStatus {
    var titleKey: UiMessageKey {
        switch self {
        case .pending: .nativeTaxonomyModerationPending
        case .resolved: .nativeTaxonomyModerationResolved
        case .dismissed: .nativeTaxonomyModerationDismissed
        }
    }
}

extension ReviewDisputeAction {
    var titleKey: UiMessageKey {
        switch self {
        case .noAction: .nativeTaxonomyModerationNoAction
        case .remove: .nativeTaxonomyModerationRemove
        case .annotate: .nativeTaxonomyModerationAnnotate
        case .dismiss: .nativeTaxonomyModerationDismissed
        }
    }
}

extension AdminReviewQueueClearanceStatus {
    var titleKey: UiMessageKey {
        switch self {
        case .rejected: .nativeTaxonomyModerationRejected
        case .inReview: .nativeTaxonomyModerationInReview
        case .approved: .nativeTaxonomyModerationApproved
        case .pending: .nativeTaxonomyModerationPending
        }
    }
}

func communityMemberRoleText(_ role: String) -> UiVerbatimText {
    switch role {
    case "owner": .message(.nativeSwiftPresentationValuesOwner)
    case "moderator": .message(.nativeSwiftPresentationValuesModerator)
    case "member": .message(.nativeSwiftPresentationValuesMember)
    default: .protocolValue(role)
    }
}

func postTypeText(_ postType: PostType) -> UiVerbatimText {
    .message(postType.titleKey)
}

func listVisibilityText(_ visibility: ListVisibility) -> UiVerbatimText {
    .message(visibility.titleKey)
}
