using System.Text.Json;
using Voucha.Client.Core.Api;

namespace Voucha.Client.Core.Tests.Api;

internal static partial class ApiFixtureCoverage
{
  public static Dictionary<string, Type> WithRelationLimitFixtures(this Dictionary<string, Type> registry)
  {
    registry["native.relation-limits.topic-follow.conflict"] = typeof(JsonElement);
    registry["native.relation-limits.rss-subscribe.conflict"] = typeof(JsonElement);
    registry["native.relation-limits.topics.import.skipped"] = typeof(TopicImportResponse);
    registry["native.relation-limits.rss-feeds.import.skipped"] = typeof(RssFeedImportStatus);
    return registry;
  }

  public static Dictionary<string, ApiRequest> WithRelationLimitEndpoints(this Dictionary<string, ApiRequest> registry)
  {
    registry["native.relation-limits.topic-follow.conflict"] =
        VouchaApiEndpoints.Bookmark("topic", "70000000-0000-7000-8000-000000005381", "follow");
    registry["native.relation-limits.rss-subscribe.conflict"] =
        VouchaApiEndpoints.Bookmark("rss_feed", "70000000-0000-7000-8000-000000005382", "subscribe");
    registry["native.relation-limits.topics.import.skipped"] = VouchaApiEndpoints.ImportTopics(["Local News"]);
    registry["native.relation-limits.rss-feeds.import.skipped"] =
        VouchaApiEndpoints.RssFeedImportStatus("70000000-0000-7000-8000-000000005383");
    return registry;
  }
}
