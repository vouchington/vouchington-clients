using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Voucha.Client.Core.Api;

namespace Voucha.Client.Core.NativeBilling;

/// <summary>One encrypted snapshot per origin and account. Reopen with the same identity after relaunch.</summary>
public sealed class MembershipEvidenceOutbox
{
  // Different session instances can briefly share an account during sign-out and reauthentication.
  private static readonly SemaphoreSlim Gate = new(1, 1);
  private readonly IMembershipEvidenceStorage storage;
  private readonly string key;

  public MembershipEvidenceOutbox(IMembershipEvidenceStorage storage, Uri origin, string accountId)
  {
    ArgumentNullException.ThrowIfNull(origin);
    ArgumentException.ThrowIfNullOrWhiteSpace(accountId);
    this.storage = storage ?? throw new ArgumentNullException(nameof(storage));
    var identity = origin.GetLeftPart(UriPartial.Authority) + "\n" + accountId;
    key = "voucha.membership.v1." + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity)));
  }

  public async Task<IReadOnlyList<NativeMembershipVerificationSubmission>> PendingAsync(CancellationToken cancellationToken)
  {
    await Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
    try
    {
      var items = await ReadAsync().ConfigureAwait(false);
      cancellationToken.ThrowIfCancellationRequested();
      return items;
    }
    finally
    {
      Gate.Release();
    }
  }

  internal Task SaveAsync(NativeMembershipVerificationSubmission body) =>
      UpdateAsync(body.IdempotencyKey, body);

  internal Task RemoveAsync(string idempotencyKey) => UpdateAsync(idempotencyKey, null);

  private async Task UpdateAsync(string idempotencyKey, NativeMembershipVerificationSubmission? addition)
  {
    await Gate.WaitAsync().ConfigureAwait(false);
    try
    {
      var items = await ReadAsync().ConfigureAwait(false);
      if (addition is not null)
      {
        items.Add(addition);
        Validate(items);
      }
      else if (items.RemoveAll(item => item.IdempotencyKey == idempotencyKey) == 0)
      {
        return;
      }

      string? expected = null;
      if (items.Count == 0)
      {
        storage.Remove(key);
      }
      else
      {
        expected = JsonSerializer.Serialize(items);
        await storage.WriteAsync(key, expected).ConfigureAwait(false);
      }

      if (await storage.ReadAsync(key).ConfigureAwait(false) != expected)
      {
        throw new IOException("Secure membership storage did not retain the requested change.");
      }
    }
    finally
    {
      Gate.Release();
    }
  }

  private async Task<List<NativeMembershipVerificationSubmission>> ReadAsync()
  {
    var value = await storage.ReadAsync(key).ConfigureAwait(false);
    if (value is null)
    {
      return [];
    }

    var items = JsonSerializer.Deserialize<List<NativeMembershipVerificationSubmission>>(value)
        ?? throw new InvalidDataException("Missing membership submissions.");
    Validate(items);
    return items;
  }

  private static void Validate(List<NativeMembershipVerificationSubmission> items)
  {
    var keys = new HashSet<string>(StringComparer.Ordinal);
    foreach (var item in items)
    {
      if (item is null || string.IsNullOrWhiteSpace(item.IdempotencyKey) || !keys.Add(item.IdempotencyKey) ||
          item.Provider is not ("apple_app_store" or "google_play" or "microsoft_store") ||
          string.IsNullOrWhiteSpace(item.PurchaseIntentId) || item.Evidence.ValueKind != JsonValueKind.Object)
      {
        throw new InvalidDataException("Invalid pending membership submission.");
      }
    }
  }
}
