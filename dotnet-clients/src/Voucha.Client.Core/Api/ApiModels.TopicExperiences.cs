using System.Text.Json.Serialization;

namespace Voucha.Client.Core.Api;

public sealed record TopicExperienceSummary(
    [property: JsonPropertyName("outcome_counts")] IReadOnlyDictionary<string, int> OutcomeCounts,
    [property: JsonPropertyName("free_form_count")] int FreeFormCount);

public sealed record TopicExperienceSummaryResponse(
    [property: JsonPropertyName("experience_summary")] TopicExperienceSummary ExperienceSummary);

/// <summary>What the posts list adds about each Experience when it is filtered by <c>experience_topic</c>.</summary>
public sealed record PostExperienceFacts(
    [property: JsonPropertyName("outcome")] string? Outcome = null,
    [property: JsonPropertyName("outcome_text")] string? OutcomeText = null,
    [property: JsonPropertyName("occurred_on")] string? OccurredOn = null,
    [property: JsonPropertyName("occurred_precision")] string? OccurredPrecision = null);
