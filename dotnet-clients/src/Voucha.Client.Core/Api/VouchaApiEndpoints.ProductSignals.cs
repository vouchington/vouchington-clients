using System.Text.Json.Serialization;
using Voucha.Client.Core.Analytics;

namespace Voucha.Client.Core.Api;

public sealed record LandingPageClickSignal(string LandingPageItemId, string? GroupMemberId = null);

internal sealed record ProductEvent(
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("page_kind")] string? PageKind,
    [property: JsonPropertyName("page_id")] string? PageId,
    [property: JsonPropertyName("target_kind")] string? TargetKind = null,
    [property: JsonPropertyName("target_id")] string? TargetId = null,
    [property: JsonPropertyName("group_member_id")] string? GroupMemberId = null,
    [property: JsonPropertyName("search_kind")] string? SearchKind = null,
    [property: JsonPropertyName("filter_name")] string? FilterName = null,
    [property: JsonPropertyName("filter_value")] string? FilterValue = null,
    [property: JsonPropertyName("method")] string? Method = null,
    [property: JsonPropertyName("list_kind")] string? ListKind = null,
    [property: JsonPropertyName("list_id")] string? ListId = null,
    [property: JsonPropertyName("item_kind")] string? ItemKind = null,
    [property: JsonPropertyName("item_id")] string? ItemId = null,
    [property: JsonPropertyName("position")] int? Position = null)
{
  internal bool IsValid => Type == "impression"
      ? Position >= 0 && IsId(ItemId) && ListKind is not null && ItemKind is not null &&
        new ReaderList(ListKind, ListId).ItemKind == ItemKind
      : Type == "filter"
      ? !string.IsNullOrEmpty(FilterValue) && SearchKind is not null && FilterName is not null
      : Type == "close"
      ? Method == "button" && TargetKind == "rss_feed_item" && IsId(TargetId) && PageKind is null && PageId is null
      : Type is "play" or "open"
      ? PageKind is null && PageId is null && GroupMemberId is null && TargetKind is "rss_feed_item" or "post" && IsId(TargetId)
      : IsId(PageId) && (TargetKind switch
      {
        null or "article_url" => TargetId is null,
        "hacker_news" => TargetId is { Length: >= 1 and <= 15 } && TargetId[0] != '0' && TargetId.All(char.IsAsciiDigit),
        _ => IsId(TargetId),
      }) && (GroupMemberId is null || IsId(GroupMemberId));

  private static bool IsId(string? id) => id is { Length: 36 } && Guid.TryParseExact(id, "D", out _);
}

public static partial class VouchaApiEndpoints
{
  internal const string ProductEventsPath = "/api/v1/events";

  internal static ApiRequest ProductEvents(IReadOnlyList<ProductEvent> events, long epoch) =>
      new(HttpMethod.Post, ProductEventsPath)
      {
        Body = new { events },
        AllowsBotChallenge = false,
        ExpectedSessionEpoch = epoch,
      };
}

public sealed partial class VouchaApiClient
{
  internal bool GlobalPrivacyControlEnabled => HasPrivacyControl("Sec-GPC") || HasPrivacyControl("x-voucha-gpc");

  private bool HasPrivacyControl(string name) =>
      httpClient.DefaultRequestHeaders.TryGetValues(name, out var values) && values.Contains("1", StringComparer.Ordinal);
}
