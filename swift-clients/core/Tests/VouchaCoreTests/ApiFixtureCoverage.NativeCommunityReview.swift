import VouchaModels

let nativeCommunityReviewCoverage: [RegisteredFixture] = [
    RegisteredFixture(id: "native.posts.author-community-review.pending-approval") {
        try assertFixtureCoversDTO($0, as: DecodedJSONValue.self)
    },
    RegisteredFixture(id: "native.posts.author-community-review.automod-held") {
        try assertFixtureCoversDTO($0, as: DecodedJSONValue.self)
    }
]
