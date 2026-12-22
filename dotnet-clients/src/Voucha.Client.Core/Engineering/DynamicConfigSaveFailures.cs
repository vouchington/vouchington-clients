using System.Net;
using System.Text.Json;
using Voucha.Client.Core.Api;

namespace Voucha.Client.Core.Engineering;

internal static class DynamicConfigSaveFailures
{
  /// <summary>The write was applied, so it must not be sent again.</summary>
  public static bool IsSavedWithoutHistory(VouchaApiException error) =>
      error.StatusCode == HttpStatusCode.InternalServerError &&
      string.Equals(error.ErrorCode, "DYNAMIC_CONFIG_SAVED_WITHOUT_HISTORY", StringComparison.Ordinal);

  /// <summary>The stored value of the field, when the server refused the save as stale.</summary>
  public static DynamicConfigValue? ConflictValue(Exception error, string field)
  {
    if (error is not VouchaApiException { StatusCode: HttpStatusCode.Conflict, ResponseBody: { } body } failure ||
        !string.Equals(failure.ErrorCode, "DYNAMIC_CONFIG_CONFLICT", StringComparison.Ordinal))
      return null;
    try
    {
      using var document = JsonDocument.Parse(body);
      return document.RootElement.TryGetProperty("current", out var current) &&
          current.ValueKind == JsonValueKind.Object &&
          current.TryGetProperty(field, out var value)
          ? value.Deserialize<DynamicConfigValue>()
          : null;
    }
    catch (JsonException)
    {
      return null;
    }
  }
}
