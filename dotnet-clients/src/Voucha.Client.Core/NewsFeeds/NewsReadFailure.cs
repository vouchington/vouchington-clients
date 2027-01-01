using System.Net;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.NewsFeeds;

internal readonly record struct NewsReadFailure(UiText Reason, DateTimeOffset? RetryAt)
{
  internal static NewsReadFailure From(Exception failure)
  {
    var reason = failure switch
    {
      HttpRequestException { StatusCode: HttpStatusCode.TooManyRequests } =>
          UiText.Localized(UiMessageKey.SharedRateLimitRetryLater),
      VouchaApiException { StatusCode: HttpStatusCode.Forbidden, IsStaffMfaRequired: true } =>
          UiText.Localized(UiMessageKey.SharedStaffMfaBannerBody),
      VouchaApiException
      {
        StatusCode: >= HttpStatusCode.BadRequest and < HttpStatusCode.InternalServerError,
        UserErrorText: { } text
      } when !string.IsNullOrWhiteSpace(text) => UiText.Verbatim(text.Trim()),
      _ => UiText.Localized(UiMessageKey.NativeDotnetCsharpActionFailed),
    };
    if (failure is not VouchaApiException api) return new(reason, null);

    // Capture a relative delay on receipt, even if a covered article is reconciled much later.
    var now = DateTimeOffset.UtcNow;
    var deadline = api.RetryAfterDate is { } date && date > now ? date : (DateTimeOffset?)null;
    if (api.RetryAfter is { } delta && delta > TimeSpan.Zero && delta <= DateTimeOffset.MaxValue - now)
      deadline = now + delta;
    else if (deadline is null && api.RetryAfterSeconds is > 0 and var seconds)
      deadline = now.AddSeconds(seconds);
    return new(reason, deadline);
  }

  internal string Message(IUiLocalization localization)
  {
    var message = localization.Resolve(Reason);
    if (RetryAt is not { } deadline || deadline <= DateTimeOffset.UtcNow) return message;
    return message + " " + localization.Format(UiMessageKey.SharedContributionRetryAt,
        ("wait", deadline.ToLocalTime().ToString("G", localization.Culture)));
  }
}
