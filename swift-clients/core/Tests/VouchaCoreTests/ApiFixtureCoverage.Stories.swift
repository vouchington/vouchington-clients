import VouchaModels

let storyFixtureCoverage: [RegisteredFixture] = [
    RegisteredFixture(id: "native.stories.get.default") {
        // Not decoded: the body is shown from the server-rendered `rss_feed_item_content_html`.
        try assertFixtureCoversDTO($0, as: StoryPageResponse.self, ignoring: [
            "rss_feed_items.01950000-0000-7000-8000-000000000009.data.markdown"
        ])
    },
    RegisteredFixture(id: "native.stories.get.after") {
        // Not decoded: the body is shown from the server-rendered `rss_feed_item_content_html`.
        try assertFixtureCoversDTO($0, as: StoryPageResponse.self, ignoring: [
            "rss_feed_items.01950000-0000-7000-8000-000000000008.data.markdown"
        ])
    }
]
