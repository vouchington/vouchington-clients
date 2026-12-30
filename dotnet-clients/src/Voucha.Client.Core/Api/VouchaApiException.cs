using System.Net;
using System.Text.Json;

namespace Voucha.Client.Core.Api;

public sealed class VouchaApiException : HttpRequestException
{
  public VouchaApiException()
  {
  }

  public VouchaApiException(string? message)
      : base(message)
  {
  }

  public VouchaApiException(string? message, Exception? innerException)
      : base(message, innerException)
  {
  }

  public VouchaApiException(string? message, Exception? innerException, HttpStatusCode? statusCode)
      : base(message, innerException, statusCode)
  {
  }

  public VouchaApiException(HttpStatusCode statusCode, string? responseBody, TimeSpan? retryAfter = null)
      : base($"Vouchington API request failed with HTTP {(int)statusCode}.", null, statusCode)
  {
    ResponseBody = responseBody;
    RetryAfter = retryAfter;
    (ErrorCode, ApiMessage, ErrorField, ErrorLimit) = ParseError(responseBody);
  }

  public string? ResponseBody { get; }

  public TimeSpan? RetryAfter { get; }

  internal DateTimeOffset? RetryAfterDate { get; init; }

  public string? ErrorCode { get; }

  public string? ApiMessage { get; }

  /// <summary>The structured data field a coded 422 refused, such as <c>result</c>.</summary>
  public string? ErrorField { get; }

  public int? ErrorLimit { get; }

  public bool IsEmailVerificationRequired =>
      string.Equals(ErrorCode, "EMAIL_VERIFICATION_REQUIRED", StringComparison.Ordinal);

  public bool IsMfaReauthRequired => HasCode("MFA_REAUTH_REQUIRED");

  public bool IsLastSignInMethodRemovalForbidden => HasCode("LAST_SIGN_IN_METHOD_REMOVAL_FORBIDDEN");

  public bool IsStaffMfaRequired => HasCode("STAFF_MFA_REQUIRED");

  private bool HasCode(string code) => string.Equals(ErrorCode, code, StringComparison.Ordinal);

  public bool IsRelationLimitReached =>
      StatusCode == HttpStatusCode.Conflict &&
      string.Equals(ErrorCode, "RELATION_LIMIT_REACHED", StringComparison.Ordinal);

  public bool IsTagLimitReached =>
      string.Equals(ErrorCode, "TAG_LIMIT_REACHED", StringComparison.Ordinal);

  private static (string? Code, string? Message, string? Field, int? Limit) ParseError(string? responseBody)
  {
    if (string.IsNullOrWhiteSpace(responseBody)) return (null, null, null, null);
    try
    {
      using var document = JsonDocument.Parse(responseBody);
      var payload = document.RootElement;
      if (payload.ValueKind != JsonValueKind.Object) return (null, null, null, null);
      if (payload.TryGetProperty("error", out var nested) && nested.ValueKind == JsonValueKind.Object)
      {
        payload = nested;
      }

      int? limit = payload.TryGetProperty("limit", out var value) &&
          value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) ? number : null;
      return (StringProperty(payload, "code"), StringProperty(payload, "message"),
          StringProperty(payload, "field"), limit);
    }
    catch (JsonException)
    {
      return (null, null, null, null);
    }
  }

  private static string? StringProperty(JsonElement payload, string name) =>
      payload.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
          ? value.GetString()
          : null;
}
