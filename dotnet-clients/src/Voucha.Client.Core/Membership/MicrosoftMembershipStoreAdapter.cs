using System.Text.Json;
using Voucha.Client.Core.Api;

namespace Voucha.Client.Core.NativeBilling;

public enum MicrosoftPurchaseStatus
{
  Unknown,
  Succeeded,
  AlreadyPurchased,
  NotPurchased,
  NetworkError,
  ServerError,
}

public interface IMicrosoftPurchaseContext : IMicrosoftStoreKeyProvider
{
  /// <summary>Null only for a successful lookup without this product. Otherwise return the full product/SKU Store ID.</summary>
  Task<string?> OwnedSubscriptionAsync(string productId, CancellationToken cancellationToken);
  Task<MicrosoftPurchaseStatus> RequestPurchaseAsync(string productId, CancellationToken cancellationToken);
}

/// <summary>The outcome is uncertain. Reconcile with the Store on the next explicit attempt.</summary>
public sealed class MicrosoftStoreReconciliationException : Exception
{
  public MicrosoftStoreReconciliationException() : base("Microsoft Store reconciliation required.") { }

  public MicrosoftStoreReconciliationException(string message) : base(message) { }

  public MicrosoftStoreReconciliationException(string message, Exception innerException) : base(message, innerException) { }
}

public sealed class MicrosoftMembershipStoreAdapter(
    IMicrosoftPurchaseContext store, ApiMembershipPurchaseTransport transport, TimeProvider clock) : IMembershipStoreAdapter
{
  private readonly IMicrosoftPurchaseContext store = store ?? throw new ArgumentNullException(nameof(store));
  private readonly ApiMembershipPurchaseTransport transport = transport ?? throw new ArgumentNullException(nameof(transport));
  private readonly TimeProvider clock = clock ?? throw new ArgumentNullException(nameof(clock));
  private int active;

  public static string? ActiveSubscriptionSku(string productId, IEnumerable<(string Sku, bool Active)> licenses)
  {
    ArgumentException.ThrowIfNullOrWhiteSpace(productId);
    ArgumentNullException.ThrowIfNull(licenses);
    string? owned = null;
    foreach (var (sku, active) in licenses)
    {
      if (!active) continue;
      if (string.IsNullOrWhiteSpace(sku)) throw new MicrosoftStoreReconciliationException();
      if (!sku.StartsWith(productId + "/", StringComparison.Ordinal)) continue;
      if (owned is not null) throw new MicrosoftStoreReconciliationException();
      owned = sku;
    }
    return owned;
  }

  public async Task<MembershipStorePurchase> PurchaseAsync(JsonElement launch, CancellationToken cancellationToken)
  {
    cancellationToken.ThrowIfCancellationRequested();
    var (product, sku) = ApiMembershipPurchaseTransport.MicrosoftLaunch(launch);
    if (Interlocked.CompareExchange(ref active, 1, 0) != 0)
      throw new InvalidOperationException("A Microsoft membership purchase is already in progress.");

    try
    {
      // Always reconcile first, including after a failed request or a lost response.
      var owned = await store.OwnedSubscriptionAsync(product, cancellationToken).ConfigureAwait(false);
      cancellationToken.ThrowIfCancellationRequested();
      if (owned is not null && owned != $"{product}/{sku}") throw new MicrosoftStoreReconciliationException();
      if (owned is null)
      {
        var status = await store.RequestPurchaseAsync(product, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        switch (status)
        {
          case MicrosoftPurchaseStatus.Succeeded:
          case MicrosoftPurchaseStatus.AlreadyPurchased:
            break;
          case MicrosoftPurchaseStatus.NotPurchased:
            throw new OperationCanceledException("Microsoft Store purchase was not completed.");
          default:
            throw new MicrosoftStoreReconciliationException();
        }
      }

      JsonElement evidence;
      try
      {
        evidence = await transport.CreateMicrosoftEvidenceAsync(launch, store, clock, cancellationToken).ConfigureAwait(false);
      }
      catch (Exception)
      {
        // Checkout may already be paid. Retain its intent without disclosing credentials.
        cancellationToken.ThrowIfCancellationRequested();
        throw new MicrosoftStoreReconciliationException();
      }
      // StorePurchaseResult has no transaction ID. Verification is bound to the intent and evidence.
      return new(null, evidence, SheetRequested: owned is null);
    }
    catch (Exception error) when (error is System.Runtime.InteropServices.COMException or IOException or
        HttpRequestException or TimeoutException)
    {
      // A failed call may have reached the Store. Never treat it as proof the user did not pay.
      cancellationToken.ThrowIfCancellationRequested();
      throw new MicrosoftStoreReconciliationException();
    }
    finally
    {
      Volatile.Write(ref active, 0);
    }
  }
}
