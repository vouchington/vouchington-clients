using System.Net;

namespace Voucha.Client.Core.Api;

/// <summary>
/// The outcome of asking the server to email a code. Both cases move the user to code entry.
/// </summary>
/// <param name="ResendAfter">How long to wait before another send; null means no wait.</param>
/// <param name="RecentlySent">The server refused because a code was already sent.</param>
public sealed record EmailCodeSendResult(TimeSpan? ResendAfter, bool RecentlySent);

public sealed partial class VouchaApiClient
{
  public Task<EmailCodeSendResult> RequestNativeEmailCodeAsync(
      string email, string turnstileToken, string? uiLocale, CancellationToken cancellationToken) =>
      RequestEmailCodeAsync(
          VouchaApiEndpoints.RequestNativeEmailOtp(email, turnstileToken, uiLocale), cancellationToken);

  public Task<EmailCodeSendResult> RequestReAuthEmailCodeAsync(CancellationToken cancellationToken) =>
      RequestEmailCodeAsync(VouchaApiEndpoints.RequestReAuthEmailToken(), cancellationToken);

  private async Task<EmailCodeSendResult> RequestEmailCodeAsync(
      ApiRequest request, CancellationToken cancellationToken)
  {
    try
    {
      var response = await SendAsync<NativeEmailTokenResponse>(request, cancellationToken).ConfigureAwait(false);
      return new(
          response.ResendAfterSeconds is int seconds ? TimeSpan.FromSeconds(seconds) : null,
          RecentlySent: false);
    }
    catch (VouchaApiException exception) when (
        exception.StatusCode == HttpStatusCode.TooManyRequests &&
        string.Equals(exception.ErrorCode, "email_code_recently_sent", StringComparison.Ordinal))
    {
      return new(exception.RetryAfter, RecentlySent: true);
    }
  }
}
