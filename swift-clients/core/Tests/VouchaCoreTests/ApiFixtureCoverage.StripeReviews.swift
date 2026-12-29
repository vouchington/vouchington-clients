import VouchaAPI
import VouchaModels

let nativeMembershipFixtureCoverage: [RegisteredFixture] = [
    RegisteredFixture(id: "native.admin.stripe-reviews.page") {
        try assertFixtureCoversDTO($0, as: Page<StripePurchaseReview>.self)
    },
    RegisteredFixture(id: "native.admin.stripe-reviews.after") {
        try assertFixtureCoversDTO($0, as: Page<StripePurchaseReview>.self)
    },
    RegisteredFixture(id: "native.admin.stripe-reviews.detail") {
        try assertFixtureCoversDTO($0, as: StripePurchaseReview.self)
    },
    RegisteredFixture(id: "native.admin.stripe-reviews.dismiss") {
        try assertFixtureCoversDTO($0, as: StripeReviewReceipt.self)
    },
    RegisteredFixture(id: "native.admin.stripe-reviews.reversal") {
        try assertFixtureCoversDTO($0, as: StripeReviewReceipt.self)
    },
    RegisteredFixture(id: "native.memberships.plans.default") {
        try assertFixtureCoversDTO($0, as: MembershipPlansResponse.self)
    },
    RegisteredFixture(id: "native.memberships.grant.default") {
        try assertFixtureCoversDTO($0, as: MembershipGrantResponse.self)
    },
    RegisteredFixture(id: "native.identity-verification-attempts.grant.default") {
        try assertFixtureCoversDTO($0, as: IdentityVerificationAttemptGrantResponse.self)
    }
]
