using System.Text.Json.Serialization;

namespace Voucha.Client.Core.Api;

public sealed record ResolvedModerationReport(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("case_id")] string CaseId,
    [property: JsonPropertyName("created_at")] DateTimeOffset CreatedAt,
    [property: JsonPropertyName("reviewed_at")] DateTimeOffset ReviewedAt,
    [property: JsonPropertyName("reporter_user_id")] string ReporterUserId,
    [property: JsonPropertyName("entity_type")] string EntityType,
    [property: JsonPropertyName("entity_id")] string EntityId,
    [property: JsonPropertyName("reason")] string Reason,
    [property: JsonPropertyName("note")] string? Note,
    [property: JsonPropertyName("status")] ModerationReportResolution Status,
    [property: JsonPropertyName("resolved_by_id")] string ResolvedById,
    [property: JsonPropertyName("reporter_display_name")] string? ReporterDisplayName = null,
    [property: JsonPropertyName("resolver_username")] string? ResolverUsername = null,
    [property: JsonPropertyName("resolver_display_name")] string? ResolverDisplayName = null,
    [property: JsonPropertyName("reporter_is_deleted")] bool? ReporterIsDeleted = null,
    [property: JsonPropertyName("resolver_is_deleted")] bool? ResolverIsDeleted = null);

public sealed record ModerationReportResolutionResponse(
    [property: JsonPropertyName("report")] ResolvedModerationReport Report);

public sealed record ModerationReportJudgementResponse(
    [property: JsonPropertyName("queued")] bool Queued,
    [property: JsonPropertyName("rerun_by_id")] string RerunById,
    [property: JsonPropertyName("run_id"), JsonRequired, JsonConverter(typeof(NonNullApiStringConverter))] string RunId);

public sealed record AdminUserWarning(
    [property: JsonPropertyName("id"), JsonRequired, JsonConverter(typeof(NonNullApiStringConverter))] string Id,
    [property: JsonPropertyName("case_id"), JsonRequired, JsonIgnore(Condition = JsonIgnoreCondition.Never)] string? CaseId,
    [property: JsonPropertyName("user_id"), JsonRequired, JsonIgnore(Condition = JsonIgnoreCondition.Never)] string? UserId,
    [property: JsonPropertyName("community_id"), JsonRequired, JsonIgnore(Condition = JsonIgnoreCondition.Never)] string? CommunityId,
    [property: JsonPropertyName("issued_by_id"), JsonRequired, JsonIgnore(Condition = JsonIgnoreCondition.Never)] string? IssuedById,
    [property: JsonPropertyName("reason"), JsonRequired, JsonConverter(typeof(NonNullApiStringConverter))] string Reason,
    [property: JsonPropertyName("public_message"), JsonRequired, JsonIgnore(Condition = JsonIgnoreCondition.Never)] string? PublicMessage,
    [property: JsonPropertyName("report_id"), JsonRequired, JsonIgnore(Condition = JsonIgnoreCondition.Never)] string? ReportId,
    [property: JsonPropertyName("revoked_at"), JsonRequired, JsonIgnore(Condition = JsonIgnoreCondition.Never)] DateTimeOffset? RevokedAt,
    [property: JsonPropertyName("revoked_by_id"), JsonRequired, JsonIgnore(Condition = JsonIgnoreCondition.Never)] string? RevokedById,
    [property: JsonPropertyName("created_at"), JsonRequired] DateTimeOffset CreatedAt);

public sealed record AdminUserWarningResponse(
    [property: JsonPropertyName("warning")] AdminUserWarning Warning);
