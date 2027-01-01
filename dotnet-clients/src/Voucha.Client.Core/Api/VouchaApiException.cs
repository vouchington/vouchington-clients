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
    details = ParseError(responseBody);
  }

  public string? ResponseBody { get; }

  public TimeSpan? RetryAfter { get; }

  internal int? BookmarkBatchLimit { get; init; }

  internal DateTimeOffset? RetryAfterDate { get; init; }

  // Convert a relative header once, when the refusal arrives, so later renders
  // and locale changes cannot push the deadline forward.
  internal DateTimeOffset? GetRetryAt(TimeProvider clock)
  {
    if (StatusCode != HttpStatusCode.TooManyRequests) return null;
    var now = clock.GetUtcNow();
    var deadline = RetryAfter is { } delay && delay > TimeSpan.Zero && delay <= DateTimeOffset.MaxValue - now
        ? now + delay : RetryAfterDate;
    return deadline is { } time && time > now ? TimeZoneInfo.ConvertTime(time, clock.LocalTimeZone) : null;
  }

  private readonly ErrorDetails details;

  public string? ErrorCode => details.Code;

  public int? RetryAfterSeconds => details.RetryAfterSeconds;

  public bool CanUpgrade => details.CanUpgrade;

  internal string? UserErrorText => details.UserErrorText;

  public string? ApiMessage => details.Message;

  /// <summary>The structured data field a coded 422 refused, such as <c>result</c>.</summary>
  public string? ErrorField => details.Field;

  public int? ErrorLimit => details.Limit;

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

  private readonly record struct ErrorDetails(
      string? Code, string? Message, string? Field, int? Limit, int? RetryAfterSeconds, bool CanUpgrade, string? UserErrorText);

  private static ErrorDetails ParseError(string? responseBody)
  {
    if (string.IsNullOrWhiteSpace(responseBody)) return default;
    try
    {
      using var document = JsonDocument.Parse(responseBody);
      var payload = document.RootElement;
      if (payload.ValueKind != JsonValueKind.Object) return default;
      var userText = StringProperty(payload, "user_error_text");
      if (payload.TryGetProperty("error", out var nested) && nested.ValueKind == JsonValueKind.Object)
      {
        payload = nested;
      }

      return new ErrorDetails(StringProperty(payload, "code"), StringProperty(payload, "message"),
          StringProperty(payload, "field"), IntegerProperty(payload, "limit"),
          IntegerProperty(payload, "retry_after_seconds"),
          payload.TryGetProperty("can_upgrade", out var upgrade) && upgrade.ValueKind == JsonValueKind.True,
          userText ?? StringProperty(payload, "user_error_text"));
    }
    catch (JsonException)
    {
      return default;
    }
  }

  private static int? IntegerProperty(JsonElement payload, string name) =>
      payload.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number &&
          value.TryGetInt32(out var number) ? number : null;

  private static string? StringProperty(JsonElement payload, string name) =>
      payload.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
          ? value.GetString()
          : null;
}
