using System.Text.Json.Serialization;

namespace Voucha.Client.Core.Api;

public sealed record ExperienceDetails(
    [property: JsonPropertyName("attempt")] string? Attempt = null,
    [property: JsonPropertyName("result")] string? Result = null,
    [property: JsonPropertyName("outcome_text")] string? OutcomeText = null,
    [property: JsonPropertyName("application_date")] string? ApplicationDate = null,
    [property: JsonPropertyName("occurred_precision")] string? OccurredPrecision = null,
    [property: JsonPropertyName("credit_score_range")] string? CreditScoreRange = null);

public static class ExperiencePresentation
{
  public static string? ExperienceSummary(this Post post)
  {
    ArgumentNullException.ThrowIfNull(post);
    if (post.PostType != "experience" || post.DeletedAt != null || post.PlaceholderState != null) return null;
    var details = post.StructuredData;
    var date = details?.ApplicationDate;
    if (details?.OccurredPrecision == "month" && date is { Length: >= 7 }) date = date[..7];
    var labels = new[] { post.ExperienceTemplateKey, details?.Attempt, details?.Result }
        .Select(label => label?.Replace('_', ' '));
    var parts = labels.Concat([details?.OutcomeText, date, details?.CreditScoreRange]);
    return string.Join(" · ", parts.Where(value => !string.IsNullOrWhiteSpace(value)));
  }
}
