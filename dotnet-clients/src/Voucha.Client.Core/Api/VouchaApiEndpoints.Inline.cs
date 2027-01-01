namespace Voucha.Client.Core.Api;

public static partial class VouchaApiEndpoints
{
  internal static ApiRequest MarkArticlesRead(IReadOnlyList<string> ids, string viewerId, long epoch) =>
      new(HttpMethod.Put, "/api/v1/bookmarks/batch")
      {
        ExpectedSessionEpoch = epoch,
        Headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["X-Expected-Viewer-Id"] = viewerId },
        Body = new { entity_type = "rss_feed_item", predicate = "read", entity_ids = ids }
      };
}
