using System.Text.Json.Serialization;

namespace Voucha.Client.Core.Api;

public sealed record PostMetricCounts(
    [property: JsonPropertyName("descendants")] int Descendants,
    [property: JsonPropertyName("children")] int Children = 0);

public readonly record struct PostCountCaps(
    [property: JsonRequired, JsonPropertyName("descendants")] bool Descendants,
    [property: JsonRequired, JsonPropertyName("children")] bool Children);

public readonly record struct PostBookmarkCaps(
    [property: JsonRequired, JsonPropertyName("follow")] bool Follow,
    [property: JsonRequired, JsonPropertyName("save")] bool Save);

public sealed record PostMetrics(
    [property: JsonPropertyName("__entity_type")] string? EntityType = null,
    [property: JsonPropertyName("id")] string? Id = null,
    [property: JsonPropertyName("count")] PostMetricCounts Count = null!,
    [property: JsonPropertyName("updated_at")] DateTimeOffset? UpdatedAt = null,
    [property: JsonPropertyName("bookmarks")] IReadOnlyDictionary<string, int>? Bookmarks = null,
    [property: JsonRequired, JsonPropertyName("count_capped")] PostCountCaps CountCapped = default,
    [property: JsonRequired, JsonPropertyName("bookmarks_capped")] PostBookmarkCaps BookmarksCapped = default);
