import VouchaAPI

/// GET /api/v1/my/landing-pages — bounded by a create-time `MAX_LANDING_PAGES` cap, so it returns
/// a plain results array with no page_info (unlike the cursor-paginated admin listing above).
struct MyLandingPageListResponse: Codable {
    let results: [LandingPageSummary]
}

struct LandingPageDetailResponse: Codable {
    let itemLimit: Int
    let landingPage: LandingPageDetail
}

struct LandingPageSummaryResponse: Codable {
    let itemLimit: Int
    let landingPage: LandingPageSummary
}

struct LandingPageCandidatesResponse: Codable {
    let pageInfo: LandingPageCandidatePageInfo
    let itemLimit: Int
    let candidates: LandingPageCandidates
}

struct LandingPageCandidates: Codable {
    let canCreateLandingPages: Bool
    let profileLinks: [ProfileLink]
    let reviews: [LandingPageReview]
    let referralLinks: [LandingPageReferralLink]
}
