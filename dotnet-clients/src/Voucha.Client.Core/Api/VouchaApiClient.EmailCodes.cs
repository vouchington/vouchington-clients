using System.Net;

namespace Voucha.Client.Core.Api;

public sealed record EmailCodeSendResult(TimeSpan? ResendAfter, bool RecentlySent);

public sealed partial class VouchaApiClient
{
  public Task<EmailCodeSendResult> RequestNativeEmailCodeAsync(string email, string turnstileToken,
      string? uiLocale, CancellationToken cancellationToken) =>
      RequestEmailCodeAsync(VouchaApiEndpoints.RequestNativeEmailOtp(email, turnstileToken, uiLocale),
          cancellationToken);

  public Task<EmailCodeSendResult> RequestReAuthEmailCodeAsync(CancellationToken cancellationToken) =>
      RequestEmailCodeAsync(VouchaApiEndpoints.RequestReAuthEmailToken(), cancellationToken);

  private async Task<EmailCodeSendResult> RequestEmailCodeAsync(ApiRequest request, CancellationToken cancellationToken)
  {
    try
    {
      var response = await SendAsync<NativeEmailTokenResponse>(request, cancellationToken).ConfigureAwait(false);
      return new(response.ResendAfterSeconds is int seconds ? TimeSpan.FromSeconds(seconds) : null,
          RecentlySent: false);
    }
    catch (VouchaApiException exception) when (exception.StatusCode == HttpStatusCode.TooManyRequests &&
        string.Equals(exception.ErrorCode, "email_code_recently_sent", StringComparison.Ordinal))
    {
      return new(exception.RetryAfter, RecentlySent: true);
    }
  }
}
