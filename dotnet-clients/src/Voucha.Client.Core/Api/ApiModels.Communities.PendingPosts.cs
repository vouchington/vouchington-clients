using System.Text.Json.Serialization;

namespace Voucha.Client.Core.Api;

public sealed record CommunityPendingPostVersion(
    [property: JsonPropertyName("review_version")] string? ReviewVersion = null);

/// <summary>The part of a pending-posts page that says where each waiting link post points.</summary>
public sealed record CommunityPendingPostDestinationsResponse(
    [property: JsonPropertyName("posts"), JsonRequired] IReadOnlyDictionary<string, CommunityPendingPostVersion> Posts,
    [property: JsonPropertyName("page_info"), JsonRequired] PageInfo PageInfo,
    [property: JsonPropertyName("post_link_embeds")] IReadOnlyDictionary<string, UrlEmbed>? PostLinkEmbeds = null);
