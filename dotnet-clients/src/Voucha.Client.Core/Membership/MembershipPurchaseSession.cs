using Voucha.Client.Core.Api;

namespace Voucha.Client.Core.NativeBilling;

public sealed partial class MembershipPurchaseSession
{
  private readonly CancellationToken accountLifetime;
  private readonly IMembershipPurchaseTransport transport;
  private readonly IMembershipStoreAdapter store;
  private readonly MembershipEvidenceOutbox outbox;
  private readonly IMembershipIdempotencyKeys keys;
  private readonly IMembershipPurchaseClock clock;
  private readonly MembershipPurchaseSignals signals;

  public MembershipPurchaseSession(
      IMembershipPurchaseTransport transport,
      IMembershipStoreAdapter store,
      MembershipEvidenceOutbox outbox,
      IMembershipIdempotencyKeys keys,
      IMembershipPurchaseClock clock,
      CancellationToken accountLifetime,
      MembershipPurchaseSignals? signals = null)
  {
    ArgumentNullException.ThrowIfNull(transport);
    ArgumentNullException.ThrowIfNull(store);
    ArgumentNullException.ThrowIfNull(outbox);
    ArgumentNullException.ThrowIfNull(keys);
    ArgumentNullException.ThrowIfNull(clock);
    this.accountLifetime = accountLifetime;
    this.transport = transport;
    this.store = store;
    this.outbox = outbox;
    this.keys = keys;
    this.clock = clock;
    this.signals = signals ?? new MembershipPurchaseSignals();
  }

  public async Task<MembershipPurchaseOutcome> PurchaseAsync(
      string productId,
      string provider,
      NativeMembershipStore surface,
      IReadOnlyList<MembershipCatalogProduct> products,
      NativeMembershipOverview overview,
      CancellationToken cancellationToken)
  {
    using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(accountLifetime, cancellationToken);
    var token = lifetime.Token;
    token.ThrowIfCancellationRequested();
    var admitted = NativeMembershipCatalog.Admission(provider, productId, surface, products, overview);
    if (admitted is not null)
    {
      return Outcome("", admitted);
    }

    var request = BeginAttempt(productId, provider, surface);
    MembershipIntentSubmission intent;
    try
    {
      intent = await SendWithRetryAsync(
          () => transport.CreateIntentAsync(request, token), token).ConfigureAwait(false);
    }
    catch (Exception error) when (!token.IsCancellationRequested && MembershipTransportFailure.IsOutage(error))
    {
      RememberRetry(request, surface);
      throw;
    }

    token.ThrowIfCancellationRequested();
    var key = request.IdempotencyKey;
    if (intent.Kind == MembershipIntentKind.Conflict)
    {
      var conflict = intent.Conflict ?? throw new InvalidOperationException("Conflict result is missing.");
      return Outcome(key, MembershipPurchaseRefusal.Conflict, conflict.EligibleAt, conflict.Management.Destination);
    }

    var created = intent.Created?.PurchaseIntent ?? throw new InvalidOperationException("Created intent is missing.");
    if (created.ProductId != productId || created.Provider != provider || string.IsNullOrWhiteSpace(created.Id))
      throw new InvalidDataException("Unexpected membership purchase intent.");

    var refusal = NativeMembershipCatalog.Refusal(created, products, surface, overview);
    if (refusal is not null) return Outcome(key, refusal);

    MembershipStorePurchase purchased;
    try
    {
      purchased = await store.PurchaseAsync(created.Launch, token).ConfigureAwait(false);
    }
    catch (Exception error) when (!token.IsCancellationRequested &&
        (error is MembershipStoreUnavailableException ||
         (surface == NativeMembershipStore.MicrosoftStore && error is MicrosoftStoreReconciliationException)))
    {
      RememberRetry(request, surface);
      throw;
    }

    var body = new NativeMembershipVerificationSubmission(purchased.Evidence, key, created.Provider, created.Id);
    // A completed store purchase belongs to this outbox even if sign-out raced the sheet.
    await outbox.SaveAsync(body).ConfigureAwait(false);
    var submitted = await AcknowledgeAsync(body, token).ConfigureAwait(false);
    var verification = await ResolveAsync(submitted, token).ConfigureAwait(false);
    token.ThrowIfCancellationRequested();
    return Outcome(body.IdempotencyKey, null, sheetRequested: purchased.SheetRequested, status: verification.Status,
        reason: verification.ReasonCode, replayed: submitted.Replayed);
  }

  public async Task<IReadOnlyList<MembershipRecovery>> RecoverAsync(CancellationToken cancellationToken)
  {
    using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(accountLifetime, cancellationToken);
    var token = lifetime.Token;
    var saved = await outbox.PendingAsync(token).ConfigureAwait(false);
    // Serialize submissions, but let each accepted payment finish independently.
    var submissions = new List<Task<MembershipVerificationSubmissionResult>>(saved.Count);
    foreach (var body in saved)
    {
      var submission = AcknowledgeAsync(body, token);
      submissions.Add(submission);
      // Wait for settlement only. CompleteSavedAsync observes the result or exception for
      // every task, so a failed submission cannot skip another payment's status reads.
      await ((Task)submission).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
    }

    return submissions.Select((submission, index) =>
    {
      var key = saved[index].IdempotencyKey;
      return new MembershipRecovery(key, CompleteSavedAsync(key, submission, cancellationToken));
    }).ToArray();
  }

  private async Task<MembershipPurchaseOutcome> CompleteSavedAsync(
      string key,
      Task<MembershipVerificationSubmissionResult> submission,
      CancellationToken caller)
  {
    using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(accountLifetime, caller);
    var cancellationToken = lifetime.Token;
    var acknowledged = await submission.ConfigureAwait(false);
    cancellationToken.ThrowIfCancellationRequested();
    var result = await ResolveAsync(acknowledged, cancellationToken).ConfigureAwait(false);
    cancellationToken.ThrowIfCancellationRequested();
    return Outcome(key, null, status: result.Status, reason: result.ReasonCode, replayed: acknowledged.Replayed);
  }

  private async Task<MembershipVerificationSubmissionResult> AcknowledgeAsync(
      NativeMembershipVerificationSubmission body,
      CancellationToken cancellationToken)
  {
    cancellationToken.ThrowIfCancellationRequested();
    var submitted = await SendWithRetryAsync(
        () => transport.SubmitVerificationAsync(body, cancellationToken), cancellationToken).ConfigureAwait(false);
    cancellationToken.ThrowIfCancellationRequested();
    if (submitted.Kind is not (MembershipVerificationKind.Created or MembershipVerificationKind.Replayed) ||
        submitted.Verification.Verification.Provider != body.Provider ||
        string.IsNullOrWhiteSpace(submitted.Verification.Verification.Id))
    {
      throw new InvalidDataException("Unexpected membership verification acknowledgement.");
    }

    await outbox.RemoveAsync(body.IdempotencyKey).ConfigureAwait(false);
    cancellationToken.ThrowIfCancellationRequested();
    return submitted;
  }

  private static MembershipPurchaseOutcome Outcome(
      string key,
      MembershipPurchaseRefusal? refusal = null,
      string? eligibleAt = null,
      string? destination = null,
      bool sheetRequested = false,
      string? status = null,
      string? reason = null,
      bool replayed = false) =>
      new(sheetRequested, key, refusal, eligibleAt, destination, status, reason, replayed);
}
