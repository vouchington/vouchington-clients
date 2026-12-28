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

  private static async Task<T> SendWithRetryAsync<T>(Func<Task<T>> send, CancellationToken cancellationToken)
  {
    try
    {
      return await send().ConfigureAwait(false);
    }
    catch (Exception error) when (MembershipTransportFailure.CanRetryImmediately(error))
    {
      cancellationToken.ThrowIfCancellationRequested();
      return await send().ConfigureAwait(false);
    }
  }
}
