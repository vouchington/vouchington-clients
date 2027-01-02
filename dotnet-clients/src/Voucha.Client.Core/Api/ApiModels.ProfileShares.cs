using System.Text.Json.Serialization;

namespace Voucha.Client.Core.Api;

public sealed record ProfileSharesResponse(
    [property: JsonPropertyName("shares_visibility")] string SharesVisibility,
    [property: JsonPropertyName("results")] IReadOnlyList<ProfileShare> Results,
    [property: JsonPropertyName("page_info")] PageInfo PageInfo) : ReadingCardEntities;

public sealed record ProfileShare(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("shared_at")] DateTimeOffset SharedAt,
    [property: JsonPropertyName("note")] string? Note,
    [property: JsonPropertyName("entity_id")] Guid? EntityId,
    [property: JsonPropertyName("entity_type")] string? EntityType,
    [property: JsonPropertyName("title")] string? Title,
    [property: JsonPropertyName("post_type")] string? PostType,
    [property: JsonPropertyName("unavailable")] bool Unavailable = false);
