using System.Text.Json;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Chat;

internal sealed record McpCountFact(
    UiMessageKey Heading,
    IReadOnlyList<(UiMessageKey Label, uint Count)> Rows) : McpResultFact
{
  internal override IReadOnlyList<string> Lines(IUiLocalization localization) =>
      [localization.Localize(Heading), .. Rows.Select(row =>
          $"{localization.Localize(row.Label)}: {localization.FormatNumber(row.Count)}")];

  internal static McpCountFact? Platform(JsonElement content) =>
      Read(content, UiMessageKey.NativeMcpFactsReferencePlatformStats,
      [
        ("topic_count", UiMessageKey.NativeMcpFactsCountsTopics),
        ("rss_feed_count", UiMessageKey.NativeMcpFactsCountsEnabledRssFeeds),
        ("post_count", UiMessageKey.NativeMcpFactsCountsPublicPosts),
        ("review_count", UiMessageKey.NativeMcpFactsCountsReviews),
        ("experience_count", UiMessageKey.NativeMcpFactsCountsExperiences),
        ("hostname_count", UiMessageKey.NativeMcpFactsCountsTrustedHostnames),
      ]);

  internal static McpCountFact? Community(JsonElement content) =>
      Read(content, UiMessageKey.NativeMcpFactsCommunityListItemCounts,
      [
        ("topic", UiMessageKey.NativeMcpFactsCountsTopics),
        ("rss_feed", UiMessageKey.NativeMcpFactsCountsRssFeeds),
        ("post", UiMessageKey.NativeMcpFactsCountsPosts),
        ("url_hostname", UiMessageKey.NativeMcpFactsCountsHostnames),
        ("url", UiMessageKey.NativeMcpFactsCountsUrls),
      ]);

  private static McpCountFact? Read(
      JsonElement content, UiMessageKey heading, (string Field, UiMessageKey Label)[] fields)
  {
    var rows = new List<(UiMessageKey, uint)>();
    foreach (var (field, label) in fields)
    {
      if (!content.TryGetProperty(field, out var value) || value.ValueKind != JsonValueKind.Number ||
          !value.TryGetUInt32(out var count)) return null;
      rows.Add((label, count));
    }

    return new McpCountFact(heading, rows);
  }
}
