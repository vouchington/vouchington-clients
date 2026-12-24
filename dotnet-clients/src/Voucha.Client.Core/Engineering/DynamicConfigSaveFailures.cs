using System.Net;
using System.Text.Json;
using Voucha.Client.Core.Api;

namespace Voucha.Client.Core.Engineering;

internal static class DynamicConfigSaveFailures
{
  /// <summary>The write was stored but is not in effect yet, so it must not be sent again.</summary>
  public static bool IsSavedNotApplied(VouchaApiException error) =>
      error.StatusCode == HttpStatusCode.InternalServerError &&
      string.Equals(error.ErrorCode, "DYNAMIC_CONFIG_SAVED_NOT_APPLIED", StringComparison.Ordinal);

  /// <summary>
  /// The stored settings, when the server refused the save as stale: the field's value, then every
  /// other string, number, or boolean in the order sent.
  /// </summary>
  public static DynamicConfigStoredValues? ConflictValues(Exception error, string field)
  {
    if (error is not VouchaApiException { StatusCode: HttpStatusCode.Conflict, ResponseBody: { } body } failure ||
        !string.Equals(failure.ErrorCode, "DYNAMIC_CONFIG_CONFLICT", StringComparison.Ordinal))
      return null;
    try
    {
      using var document = JsonDocument.Parse(body);
      if (!document.RootElement.TryGetProperty("current", out var current) ||
          current.ValueKind != JsonValueKind.Object)
        return null;
      DynamicConfigValue? saved = null;
      var related = new List<KeyValuePair<string, DynamicConfigValue>>();
      foreach (var setting in current.EnumerateObject())
      {
        if (setting.Value.ValueKind is not (JsonValueKind.String or JsonValueKind.Number
            or JsonValueKind.True or JsonValueKind.False))
          continue;
        var value = setting.Value.Deserialize<DynamicConfigValue>()!;
        if (setting.NameEquals(field)) saved = value;
        else related.Add(new(setting.Name, value));
      }
      return saved is null ? null : new(saved, related);
    }
    catch (JsonException)
    {
      return null;
    }
  }
}

internal sealed record DynamicConfigStoredValues(
    DynamicConfigValue Current, IReadOnlyList<KeyValuePair<string, DynamicConfigValue>> Related);
