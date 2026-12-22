using System.Text.Json;
using Voucha.Client.Core.Support;

namespace Voucha.Client.Core.Posts;

public sealed partial class PostComposeViewModel
{
  private static readonly HashSet<string> CreditScoreRanges =
      ["300-579", "580-669", "670-739", "740-799", "800-850"];

  private bool TryParseStructuredData(out JsonElement? element)
  {
    element = null;
    if (string.IsNullOrWhiteSpace(StructuredDataJson)) return true;
    try
    {
      using var document = JsonDocument.Parse(StructuredDataJson);
      element = document.RootElement.Clone();
      return true;
    }
    catch (JsonException)
    {
      return false;
    }
  }

  private bool HasValidStructuredData()
  {
    if (!TryParseStructuredData(out var parsed) || parsed is null) return false;
    var data = parsed.Value;
    if (data.ValueKind != JsonValueKind.Object) return false;
    if (!HasValidTopicIds(data) || data.TryGetProperty("vertical", out _) ||
        data.TryGetProperty("schema_version", out _) ||
        !data.TryGetProperty("application_date", out var date) || date.ValueKind != JsonValueKind.String ||
        !DateOnly.TryParseExact(date.GetString(), "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.None, out var day) ||
        !data.TryGetProperty("attempt", out var attempt) || attempt.ValueKind != JsonValueKind.String ||
        !data.TryGetProperty("result", out var result) || result.ValueKind != JsonValueKind.String)
      return false;
    if (data.TryGetProperty("occurred_precision", out _) &&
        !(HasStringValue(data, "occurred_precision", "day") ||
          (day.Day == 1 && HasStringValue(data, "occurred_precision", "month")))) return false;
    if (data.TryGetProperty("credit_score_range", out _) &&
        !HasAllowedStringValue(data, "credit_score_range", CreditScoreRanges)) return false;

    var template = TrimmedText.NonEmpty(ExperienceTemplateKey);
    if (template is not ("credit_card" or "bank_account")) return false;
    var outcome = result.GetString();
    return attempt.GetString() switch
    {
      "apply" => outcome is "approved" or "pending" or "denied" ||
          (template == "credit_card" && outcome == "counter_offer"),
      "credit_limit_increase" when template == "credit_card" => outcome is "approved" or "pending" or "denied",
      "retention_call" when template == "credit_card" => outcome is "offer" or "pending" or "denied" or "retention_offer",
      "sign_up_bonus" => outcome is "offer" or "pending" or "denied" or "sign_up_bonus",
      _ => false,
    };
  }

  private static bool HasValidTopicIds(JsonElement data)
  {
    if (!data.TryGetProperty("topic_ids", out var property) ||
        property.ValueKind != JsonValueKind.Array ||
        property.GetArrayLength() is < 1 or > 5)
    {
      return false;
    }

    var topicIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    foreach (var item in property.EnumerateArray())
    {
      if (item.ValueKind != JsonValueKind.String ||
          TrimmedText.NonEmpty(item.GetString()) is not { } topicId ||
          !Guid.TryParse(topicId, out _) ||
          !topicIds.Add(topicId))
      {
        return false;
      }
    }
    return true;
  }

  private static bool HasStringValue(JsonElement data, string propertyName, string expected) =>
      data.TryGetProperty(propertyName, out var property) &&
      property.ValueKind == JsonValueKind.String &&
      string.Equals(property.GetString(), expected, StringComparison.Ordinal);

  private static bool HasAllowedStringValue(
      JsonElement data,
      string propertyName,
      HashSet<string> allowedValues) =>
      data.TryGetProperty(propertyName, out var property) &&
      property.ValueKind == JsonValueKind.String &&
      TrimmedText.NonEmpty(property.GetString()) is { } value &&
      allowedValues.Contains(value);
}
