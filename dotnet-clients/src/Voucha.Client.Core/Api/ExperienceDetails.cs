using System.Text.Json;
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
    [property: JsonPropertyName("topic_ids")] IReadOnlyList<string>? TopicIds = null)
{
  [JsonIgnore]
  internal JsonElement? ReceivedFields { get; init; }
}

// Verification binds all template fields, including explicit nulls and nested values outside the summary.
internal sealed class ExperienceDetailsConverter : JsonConverter<ExperienceDetails>
{
  public override ExperienceDetails Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
  {
    var fields = JsonElement.ParseValue(ref reader);
    var summary = fields.Deserialize<ExperienceDetails>(options) ?? throw new JsonException();
    return summary with { ReceivedFields = fields };
  }

  public override void Write(Utf8JsonWriter writer, ExperienceDetails value, JsonSerializerOptions options) =>
      JsonSerializer.Serialize(writer, value, options);
}
