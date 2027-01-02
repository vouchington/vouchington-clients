using System.Text.Json;
using Voucha.Client.Core.Api;

namespace Voucha.Client.Core.NativeBilling;

public enum MembershipIntentKind
{
  Created,
  Conflict,
}

public sealed record MembershipIntentSubmission(
    MembershipIntentKind Kind,
    NativeMembershipPurchaseIntentResponse? Created,
    NativeMembershipPurchaseConflict? Conflict);

public enum MembershipVerificationKind
{
  Created,
  Replayed,
}

public sealed record MembershipVerificationSubmissionResult(
    MembershipVerificationKind Kind,
    NativeMembershipVerificationResponse Verification)
{
  public bool Replayed => Kind == MembershipVerificationKind.Replayed;
}

public sealed record MembershipStorePurchase(string? TransactionIdentity, JsonElement Evidence, bool SheetRequested = true);

public sealed record MembershipPurchaseOutcome(
    bool SheetRequested,
    string IdempotencyKey,
    MembershipPurchaseRefusal? Refusal,
    string? EligibleAt,
    string? ManagementDestination,
    string? VerificationStatus,
    string? VerificationReason,
    bool Replayed);

/// <summary>Observe each completion independently. Cancel the recovery or account token to stop tracking.</summary>
public sealed record MembershipRecovery(string IdempotencyKey, Task<MembershipPurchaseOutcome> Completion);

public interface IMembershipPurchaseTransport
{
  Task<MembershipIntentSubmission> CreateIntentAsync(
      NativeMembershipIntentBody body,
      CancellationToken cancellationToken);

  Task<MembershipVerificationSubmissionResult> SubmitVerificationAsync(
      NativeMembershipVerificationSubmission body,
      CancellationToken cancellationToken);

  Task<NativeMembershipVerificationResponse> VerificationAsync(string id, CancellationToken cancellationToken);

  Task<NativeMembershipOverview> MembershipAsync(CancellationToken cancellationToken);
}

/// <summary>The store was unavailable and the adapter confirmed that no payment was made or is pending.</summary>
public sealed class MembershipStoreUnavailableException : Exception
{
  public MembershipStoreUnavailableException() { }

  public MembershipStoreUnavailableException(string message) : base(message) { }

  public MembershipStoreUnavailableException(string message, Exception innerException) : base(message, innerException) { }
}

public interface IMembershipStoreAdapter
{
  Task<MembershipStorePurchase> PurchaseAsync(JsonElement launch, CancellationToken cancellationToken);
}

/// <summary>Encrypted platform storage. Missing values return null. Storage errors must propagate.</summary>
public interface IMembershipEvidenceStorage
{
  Task<string?> ReadAsync(string key);

  Task WriteAsync(string key, string value);

  void Remove(string key);
}

public interface IMembershipIdempotencyKeys
{
  string NextKey();
}

public interface IMembershipPurchaseClock
{
  DateTimeOffset Now { get; }

  Task SleepAsync(TimeSpan delay, CancellationToken cancellationToken);
}

public sealed class MembershipPurchaseSignals
{
  private TaskCompletionSource next = new(TaskCreationOptions.RunContinuationsAsynchronously);

  internal Task NextUpdate => Volatile.Read(ref next).Task;

  public void NoteForeground()
  {
    var updated = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    Interlocked.Exchange(ref next, updated).TrySetResult();
  }

  public void NoteStoreUpdate() => NoteForeground();
}
