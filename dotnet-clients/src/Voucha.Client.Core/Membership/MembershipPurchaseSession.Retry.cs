using Voucha.Client.Core.Api;

namespace Voucha.Client.Core.NativeBilling;

public sealed partial class MembershipPurchaseSession
{
  private readonly Lock attemptGate = new();
  private NativeMembershipIntentBody? latest;
  private NativeMembershipStore? unpaidSurface;

  private NativeMembershipIntentBody BeginAttempt(string productId, string provider, NativeMembershipStore surface)
  {
    lock (attemptGate)
    {
      var key = unpaidSurface == surface && latest is { } previous &&
          previous.ProductId == productId && previous.Provider == provider
          ? previous.IdempotencyKey
          : keys.NextKey();
      unpaidSurface = null;
      latest = new NativeMembershipIntentBody(key, productId, provider);
      return latest;
    }
  }

  private void RememberUnpaid(NativeMembershipIntentBody request, NativeMembershipStore surface)
  {
    lock (attemptGate)
    {
      // An older launch can fail after a later purchase. Never reinstate its key.
      if (ReferenceEquals(latest, request)) unpaidSurface = surface;
    }
  }

  private static bool IsOutage(Exception error) => error switch
  {
    VouchaApiDecodeException => false,
    HttpRequestException { StatusCode: { } status } => (int)status is 500 or 502 or 503 or 504,
    HttpRequestException request => request.HttpRequestError is HttpRequestError.Unknown or
        HttpRequestError.NameResolutionError or HttpRequestError.ConnectionError or HttpRequestError.ResponseEnded,
    TimeoutException or OperationCanceledException { InnerException: TimeoutException } => true,
    _ => false,
  };

  private static async Task<T> SendWithRetryAsync<T>(Func<Task<T>> send, CancellationToken cancellationToken)
  {
    try
    {
      return await send().ConfigureAwait(false);
    }
    catch (Exception error) when (IsOutage(error) && error is not VouchaApiException { RetryAfter: not null })
    {
      cancellationToken.ThrowIfCancellationRequested();
      return await send().ConfigureAwait(false);
    }
  }
}
