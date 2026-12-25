using Voucha.Client.Core.Api;
using Voucha.Client.Core.Posts;

namespace Voucha.Client.Core.Tests.Api;

internal static partial class ApiFixtureCoverage
{
  // The fixture carries whole post rows; the app reads none of these.
  private static string[] UnreadExperiencePostPaths() =>
  [
    .. Enumerable.Range(1111, 4).SelectMany(suffix => UnreadPostRowPaths
        .Select(path => path["post.".Length..])
        .Concat(["structured_data.currency", "structured_data.topic_ids"])
        .Select(path => $"posts.70000000-0000-7000-8000-00000000{suffix}.{path}")),
  ];

  public static Dictionary<string, Type> WithTopicExperienceFixtures(this Dictionary<string, Type> registry)
  {
    registry["native.topics.experiences.list"] = typeof(PostsFeedResponse);
    registry["native.topics.experiences.summary"] = typeof(TopicExperienceSummaryResponse);
    return registry;
  }

  private static Dictionary<string, ApiRequest> WithTopicExperienceEndpoints(
      this Dictionary<string, ApiRequest> registry)
  {
    registry["native.topics.experiences.list"] = VouchaApiEndpoints.AllPosts(new FetchPostsRequest(
        PostTypes: "experience", ExperienceTopic: "fixture-rewards-card", Sort: "new", Limit: 25,
        TimeRange: PostTimeRanges.AllTime));
    registry["native.topics.experiences.summary"] =
        VouchaApiEndpoints.TopicExperienceSummary("fixture-rewards-card");
    return registry;
  }
}
