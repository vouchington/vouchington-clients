using Voucha.Client.Core.Api;
using Voucha.Client.Core.Posts;

namespace Voucha.Client.Core.Tests.Api;

internal static partial class ApiFixtureCoverage
{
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
