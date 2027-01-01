import VouchaModels

let nativeCommunityReviewCoverage: [RegisteredFixture] = [
    RegisteredFixture(id: "native.posts.author-review.ratings") {
        try assertFixtureCoversDTO($0, as: DecodedJSONValue.self)
    },
    RegisteredFixture(id: "native.posts.author-community-review.pending-approval") {
        try assertFixtureCoversDTO($0, as: DecodedJSONValue.self)
    },
    RegisteredFixture(id: "native.posts.author-community-review.community-rejected") {
        try assertFixtureCoversDTO($0, as: DecodedJSONValue.self)
    },
    RegisteredFixture(id: "native.posts.moderator-removed-community-post") {
        try assertFixtureCoversDTO($0, as: DecodedJSONValue.self)
    },
    RegisteredFixture(id: "native.posts.author-community-review.automod-held") {
        try assertFixtureCoversDTO($0, as: DecodedJSONValue.self)
    }
]
