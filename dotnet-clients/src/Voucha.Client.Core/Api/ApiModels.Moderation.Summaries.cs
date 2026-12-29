using System.Text.Json.Serialization;

namespace Voucha.Client.Core.Api;

public sealed record StaffModerationDisputeListResponse(
    [property: JsonPropertyName("disputes")] IReadOnlyList<ModerationDisputeSummary> Disputes,
    [property: JsonPropertyName("page_info")] PageInfo PageInfo);

public sealed record StaffModerationAppealListResponse(
    [property: JsonPropertyName("appeals"), JsonConverter(typeof(StaffAppealSummariesConverter))]
    IReadOnlyList<ModerationAppealSummary> Appeals,
    [property: JsonPropertyName("page_info")] PageInfo PageInfo);

public sealed record StaffClassifier(
    string Id,
    string Slug,
    string Primitive,
    [property: JsonPropertyName("candidate_kind")] string CandidateKind,
    [property: JsonPropertyName("activated_at")] DateTimeOffset? ActivatedAt,
    [property: JsonPropertyName("deactivated_at")] DateTimeOffset? DeactivatedAt,
    [property: JsonPropertyName("active_prompt_version")] ClassifierPrompt? ActivePromptVersion);

public sealed record ClassifierPrompt(
    string Id,
    [property: JsonPropertyName("model_name")] string ModelName,
    [property: JsonPropertyName("model_provider")] string ModelProvider,
    [property: JsonPropertyName("default_lower_threshold")] double DefaultLowerThreshold,
    [property: JsonPropertyName("default_upper_threshold")] double DefaultUpperThreshold,
    [property: JsonPropertyName("activated_at")] DateTimeOffset? ActivatedAt);
