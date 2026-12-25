import VouchaModels

let storyFixtureCoverage: [RegisteredFixture] = [
    RegisteredFixture(id: "native.stories.get.default") {
        // Not decoded: story pages show no item body, and the article page renders the detail
        // response's `content_html`.
        try assertFixtureCoversDTO($0, as: StoryPageResponse.self, ignoring: [
            "rss_feed_items.01950000-0000-7000-8000-000000000009.data.markdown"
        ])
    },
    RegisteredFixture(id: "native.stories.get.after") {
        // Not decoded: story pages show no item body, and the article page renders the detail
        // response's `content_html`.
        try assertFixtureCoversDTO($0, as: StoryPageResponse.self, ignoring: [
            "rss_feed_items.01950000-0000-7000-8000-000000000008.data.markdown"
        ])
    }
]
