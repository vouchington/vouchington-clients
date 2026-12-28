using System.Text.Json;
using System.Text.Json.Serialization;

namespace Voucha.Client.Core.Api;

#pragma warning disable CA1054, CA1056, CA1720

public sealed record ReportIntegrityFlag(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("post_id")] string? PostId,
    [property: JsonPropertyName("reported_user_id")] string? ReportedUserId,
    [property: JsonPropertyName("hostname_id")] string? HostnameId,
    [property: JsonPropertyName("rss_feed_item_id")] string? RssFeedItemId,
    [property: JsonPropertyName("flag_type")] string FlagType,
    [property: JsonPropertyName("reporter_count")] int ReporterCount,
    [property: JsonPropertyName("new_account_reporter_percent")] double NewAccountReporterPct,
    [property: JsonPropertyName("details")] IReadOnlyDictionary<string, JsonElement> Details,
    [property: JsonPropertyName("resolved_at")] DateTimeOffset? ResolvedAt,
    [property: JsonPropertyName("resolved_by_id")] string? ResolvedById,
    [property: JsonPropertyName("resolution")] string? Resolution,
    [property: JsonPropertyName("created_at")] DateTimeOffset CreatedAt,
    [property: JsonPropertyName("vote_count")] int? VoteCount = null,
    [property: JsonPropertyName("entity_label"), JsonRequired, JsonConverter(typeof(NonNullApiStringConverter))] string EntityLabel = "",
    [property: JsonPropertyName("reported_username")] string? ReportedUsername = null,
    [property: JsonPropertyName("resolver_username")] string? ResolverUsername = null,
    [property: JsonPropertyName("resolver_display_name")] string? ResolverDisplayName = null,
    [property: JsonPropertyName("resolver_is_deleted")] bool? ResolverIsDeleted = null);

public sealed record ReportIntegrityFlagsResponse(
    [property: JsonPropertyName("results")] IReadOnlyList<ReportIntegrityFlag> Results,
    [property: JsonPropertyName("page_info")] PageInfo PageInfo);

public sealed record ReportIntegrityFlagResponse(
    [property: JsonPropertyName("flag")] ReportIntegrityFlag Flag);

public sealed record ReportAbusePenalty(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("user_id")] string UserId,
    [property: JsonPropertyName("reason")] string? Reason = null,
    [property: JsonPropertyName("source_flag_id")] string? SourceFlagId = null,
    [property: JsonPropertyName("created_by_id")] string? CreatedById = null,
    [property: JsonPropertyName("revoked_at")] DateTimeOffset? RevokedAt = null,
    [property: JsonPropertyName("revoked_by_id")] string? RevokedById = null,
    [property: JsonPropertyName("created_at")] DateTimeOffset? CreatedAt = null,
    [property: JsonPropertyName("updated_at")] DateTimeOffset? UpdatedAt = null,
    [property: JsonPropertyName("user_username")] string? UserUsername = null,
    [property: JsonPropertyName("user_display_name")] string? UserDisplayName = null,
    [property: JsonPropertyName("creator_username")] string? CreatorUsername = null,
    [property: JsonPropertyName("creator_display_name")] string? CreatorDisplayName = null,
    [property: JsonPropertyName("revoker_username")] string? RevokerUsername = null,
    [property: JsonPropertyName("revoker_display_name")] string? RevokerDisplayName = null,
    [property: JsonPropertyName("source_flag_type")] string? SourceFlagType = null,
    [property: JsonPropertyName("reviewed_by_id")] string? ReviewedById = null,
    [property: JsonPropertyName("reviewed_at")] DateTimeOffset? ReviewedAt = null,
    [property: JsonPropertyName("review_due_at")] DateTimeOffset? ReviewDueAt = null,
    [property: JsonPropertyName("creator_is_deleted")] bool? CreatorIsDeleted = null,
    [property: JsonPropertyName("revoker_is_deleted")] bool? RevokerIsDeleted = null,
    [property: JsonPropertyName("user_is_deleted")] bool? UserIsDeleted = null);

public sealed record ReportIntegrityPenaltyResponse(
    [property: JsonPropertyName("flag")] ReportIntegrityFlag Flag,
    [property: JsonPropertyName("penalized_user_count")] int PenalizedUserCount,
    [property: JsonPropertyName("penalties")] IReadOnlyList<ReportAbusePenalty> Penalties);

public sealed record ReportIntegrityPenaltiesResponse(
    [property: JsonPropertyName("results")] IReadOnlyList<ReportAbusePenalty> Results,
    [property: JsonPropertyName("page_info")] PageInfo PageInfo);

public sealed record ReportAbusePenaltyResponse(
    [property: JsonPropertyName("penalty")] ReportAbusePenalty Penalty,
    [property: JsonPropertyName("penaltyId")] string? PenaltyId = null,
    [property: JsonPropertyName("userId")] string? UserId = null);

public enum IntegrityFlagStatus
{
  Pending,
  Resolved,
  All,
}

public enum IntegrityPenaltyStatus
{
  Active,
  Revoked,
  All,
}

public enum ReportIntegrityPatchResolution
{
  Dismissed,
}

#pragma warning restore CA1054, CA1056, CA1720
