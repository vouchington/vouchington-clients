using System.Text.Json.Serialization;

namespace Voucha.Client.Core.Api;

public sealed record ExperienceDetails(
    [property: JsonPropertyName("attempt")] string? Attempt = null,
    [property: JsonPropertyName("result")] string? Result = null,
    [property: JsonPropertyName("outcome_text")] string? OutcomeText = null,
    [property: JsonPropertyName("application_date")] string? ApplicationDate = null,
    [property: JsonPropertyName("occurred_precision")] string? OccurredPrecision = null,
    [property: JsonPropertyName("credit_score_range")] string? CreditScoreRange = null,
    [property: JsonPropertyName("currency")] string? Currency = null,
    [property: JsonPropertyName("topic_ids")] IReadOnlyList<string>? TopicIds = null);
