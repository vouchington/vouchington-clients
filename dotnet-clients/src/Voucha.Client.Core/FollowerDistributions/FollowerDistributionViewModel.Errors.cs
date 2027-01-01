using System.Net;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.FollowerDistributions;

public sealed partial class FollowerDistributionViewModel
{
  private readonly TimeProvider clock;
  private DateTimeOffset? retryAt;

  public string FailureMessage(bool share, IUiLocalization localization)
  {
    ArgumentNullException.ThrowIfNull(localization);
    if (!IsCurrent || Error is null) return string.Empty;
    var key = Error switch
    {
      HttpRequestException { StatusCode: HttpStatusCode.TooManyRequests } => UiMessageKey.SharedRateLimitRetryLater,
      VouchaApiException { StatusCode: HttpStatusCode.BadRequest, ErrorCode: "MODERATION_VIOLATION" } =>
          UiMessageKey.NativeFollowerDistributionNoteRejected,
      HttpRequestException { StatusCode: HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout } =>
          UiMessageKey.ExtractedCommunitiesPersonalEvalsUnavailable,
      HttpRequestException { StatusCode: null or HttpStatusCode.RequestTimeout }
          or OperationCanceledException { InnerException: TimeoutException } =>
          UiMessageKey.ExtractedAuthLoginFormUnableToConnectPleaseTryAgainA2f03233,
      _ => share ? UiMessageKey.NativeSwiftFollowerDistributionUnableToShare : UiMessageKey.NativeSwiftFollowerDistributionUnableToSend,
    };
    var message = localization.Localize(key);
    return retryAt is { } time && time > clock.GetUtcNow()
        ? message + " " + time.ToString("G", localization.Culture)
        : message;
  }
}
