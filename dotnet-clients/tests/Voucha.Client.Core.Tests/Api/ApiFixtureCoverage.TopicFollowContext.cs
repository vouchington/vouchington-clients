using Voucha.Client.Core.Api;

namespace Voucha.Client.Core.Tests.Api;

internal static partial class ApiFixtureCoverage
{
  public static Dictionary<string, Type> WithTopicFollowContextFixtures(this Dictionary<string, Type> registry)
  {
    registry["native.topics.follow-context.exact-page"] = typeof(TopicFollowContextResponse);
    registry["native.topics.follow-context.lower-bound-page"] = typeof(TopicFollowContextResponse);
    registry["native.topics.follow-context.continuation-page"] = typeof(TopicFollowContextResponse);
    return registry;
  }

  private static Dictionary<string, ApiRequest> WithTopicFollowContextEndpoints(
      this Dictionary<string, ApiRequest> registry)
  {
    registry["native.topics.follow-context.exact-page"] =
        VouchaApiEndpoints.TopicFollowContext("follow-context-exact");
    registry["native.topics.follow-context.lower-bound-page"] =
        VouchaApiEndpoints.TopicFollowContext("follow-context-lower-bound");
    registry["native.topics.follow-context.continuation-page"] =
        VouchaApiEndpoints.TopicFollowContext("follow-context-lower-bound", "fixture-topic-follower-cursor");
    return registry;
  }
}
