enum NativeTopicRecommendationsTab: String, CaseIterable, Identifiable {
    case recommendations
    case hashtags

    var id: Self {
        self
    }
}
