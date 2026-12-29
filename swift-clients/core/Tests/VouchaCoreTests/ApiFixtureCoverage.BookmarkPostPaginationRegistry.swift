import VouchaModels

let bookmarkPostPaginationFixtureCoverage: [RegisteredFixture] = [
    RegisteredFixture(id: "native.bookmarks.posts.saved.next-page") {
        try assertFixtureCoversDTO($0, as: BookmarkedPostsResponse<Post>.self)
    }
]
