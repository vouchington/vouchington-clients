import VouchaModels

struct PostImagePlacementResponse: Codable {
    let images: [PostImagePlacement]
}

enum CopyrightImageSimilarityAvailability: String, Codable {
    case available, unavailable
}

struct CopyrightImageSimilarityCandidate: Codable, Identifiable {
    let placementId: String
    let placementRevision: Int
    let imageId: String
    let postId: String
    let similarity: Double

    var id: String {
        placementId
    }
}

struct CopyrightSimilarityCandidatesResponse: Codable {
    let availability: CopyrightImageSimilarityAvailability
    let copyrightImageSimilarityCandidates: [CopyrightImageSimilarityCandidate]
}
