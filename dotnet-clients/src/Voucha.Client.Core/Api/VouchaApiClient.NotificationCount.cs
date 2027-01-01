namespace Voucha.Client.Core.Api;

public sealed partial class VouchaApiClient
{
  public Task<NotificationCount> FetchUnreadNotificationsAsync(CancellationToken cancellationToken = default) =>
      SendAsync<NotificationCount>(VouchaApiEndpoints.UnreadNotifications(), cancellationToken);

  private async Task<NotificationCount?> ReadReceiptAsync(ApiRequest request, CancellationToken cancellationToken)
  {
    try
    {
      return await SendAsync<NotificationCount>(request, cancellationToken).ConfigureAwait(false);
    }
    catch (VouchaApiDecodeException)
    {
      // An empty or malformed receipt does not undo a successful mark-read.
      return null;
    }
  }
}
