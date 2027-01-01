using Voucha.Client.Core.Posts;

namespace Voucha.Client.Core.Api;

public static partial class VouchaApiEndpoints
{
  public static ApiRequest Posts(
      string feedType = "any",
      string? after = null,
      int limit = 20,
      string? postTypes = null,
      string? timeRange = PostTimeRanges.LastWeek) =>
      Get(
          $"/api/v1/feeds/posts/{Path(feedType)}",
          Query(
              ("limit", limit),
              ("sort", "hot"),
              ("after", after),
              ("post_types", postTypes),
              ("time_range", timeRange)));

  public static ApiRequest AllPosts(FetchPostsRequest request)
  {
    ArgumentNullException.ThrowIfNull(request);
    return Get(
        "/api/v1/posts",
        Query(
            ("q", request.Query),
            ("post_types", request.PostTypes),
            ("topics", request.Topics),
            ("review_topic", request.ReviewTopic),
            ("creator", request.Creator),
            ("experience_template_key", request.ExperienceTemplateKey),
            ("experience_topic", request.ExperienceTopic),
            ("experience_result", request.ExperienceResult),
            ("experience_credit_score_range", request.ExperienceCreditScoreRange),
            ("sort", request.Sort),
            ("limit", request.Limit),
            ("after", request.After),
            ("semantic_search_query", request.SemanticSearchQuery),
            ("time_range", request.TimeRange),
            ("has_hacker_news_references", Bool(request.HasHackerNewsReferences))));
  }

  public static ApiRequest Post(string postIdOrSlug) =>
      Get($"/api/v1/posts/{Path(postIdOrSlug)}");

  public static ApiRequest UserShares(string userId, string? after = null) =>
      Get($"/api/v1/users/{Path(userId)}/shares", Query(("limit", 25), ("after", after)));

  public static ApiRequest DeleteShare(Guid distributionId) =>
      new(HttpMethod.Delete, $"/api/v1/shares/{distributionId:D}");

  public static ApiRequest SharePostWithFollowers(string postIdOrSlug, string? note = null) =>
      new(HttpMethod.Post, $"/api/v1/posts/{Path(postIdOrSlug)}/shares") { Body = note is null ? null : new FollowerShareBody(note) };

  public static ApiRequest SendPostToFollowers(
      string postIdOrSlug,
      FollowerDistributionBody body) =>
      new(HttpMethod.Post, $"/api/v1/posts/{Path(postIdOrSlug)}/sends") { Body = body };

  public static ApiRequest Report(ReportBody body) =>
      new(HttpMethod.Post, "/api/v1/reports") { Body = body };

  public static ApiRequest ReferralProgramValidationInfo(string topicIdOrSlug) =>
      Get($"/api/v1/topics/{Path(topicIdOrSlug)}/referral-program/validation-info");
}
