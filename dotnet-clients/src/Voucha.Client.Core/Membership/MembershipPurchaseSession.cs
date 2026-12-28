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

    var key = keys.NextKey();
    var intent = await CreateIntentAsync(
        new NativeMembershipIntentBody(key, productId, provider),
        token).ConfigureAwait(false);
    token.ThrowIfCancellationRequested();
    if (intent.Kind == MembershipIntentKind.Conflict)
    {
      var conflict = intent.Conflict ?? throw new InvalidOperationException("Conflict result is missing.");
      return Outcome(key, MembershipPurchaseRefusal.Conflict, conflict.EligibleAt, conflict.Management.Destination);
    }

    var created = intent.Created ?? throw new InvalidOperationException("Created intent is missing.");
    if (created.PurchaseIntent.ProductId != productId || created.PurchaseIntent.Provider != provider ||
        string.IsNullOrWhiteSpace(created.PurchaseIntent.Id))
    {
      throw new InvalidDataException("Unexpected membership purchase intent.");
    }

    return await FinishAsync(key, created, surface, products, overview, token).ConfigureAwait(false);
  }

  private async Task<MembershipPurchaseOutcome> FinishAsync(
      string key,
      NativeMembershipPurchaseIntentResponse response,
      NativeMembershipStore surface,
      IReadOnlyList<MembershipCatalogProduct> products,
      NativeMembershipOverview overview,
      CancellationToken cancellationToken)
  {
    var intent = response.PurchaseIntent;
    var refusal = NativeMembershipCatalog.Refusal(intent, products, surface, overview);
    if (refusal is not null)
    {
      return Outcome(key, refusal);
    }

    // The launch, including app_account_token, is forwarded unchanged.
    var purchased = await store.PurchaseAsync(intent.Launch, cancellationToken).ConfigureAwait(false);
    var body = new NativeMembershipVerificationSubmission(
        purchased.Evidence,
        key,
        intent.Provider,
        intent.Id);
    // A completed store purchase belongs to this outbox even if sign-out raced the sheet.
    await outbox.SaveAsync(body).ConfigureAwait(false);
    var submitted = await AcknowledgeAsync(body, cancellationToken).ConfigureAwait(false);
    var verification = await ResolveAsync(submitted, cancellationToken).ConfigureAwait(false);
    cancellationToken.ThrowIfCancellationRequested();
    return Outcome(key, null, sheetRequested: true, status: verification.Status,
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
    var submitted = await SubmitAsync(body, cancellationToken).ConfigureAwait(false);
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
