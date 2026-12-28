namespace Voucha.Client.Core.Api;

internal static class MembershipTransportFailure
{
  internal static bool IsOutage(Exception error) => error switch
  {
    VouchaApiDecodeException => false,
    HttpRequestException { StatusCode: { } status } => (int)status is 500 or 502 or 503 or 504,
    HttpRequestException request => request.HttpRequestError is HttpRequestError.Unknown or
        HttpRequestError.NameResolutionError or HttpRequestError.ConnectionError or HttpRequestError.ResponseEnded,
    HttpIOException stream => stream.HttpRequestError is HttpRequestError.ResponseEnded or HttpRequestError.ConnectionError,
    TimeoutException or OperationCanceledException { InnerException: TimeoutException } => true,
    _ => false,
  };

  internal static bool CanRetryImmediately(Exception error) =>
      IsOutage(error) && error is not VouchaApiException { RetryAfter: not null };
}
