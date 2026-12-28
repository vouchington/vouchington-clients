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
    return await VerifyAsync(body, true, cancellationToken).ConfigureAwait(false);
  }

  public async Task<IReadOnlyList<MembershipPurchaseOutcome>> RecoverAsync(CancellationToken cancellationToken)
  {
    using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(accountLifetime, cancellationToken);
    var token = lifetime.Token;
    var outcomes = new List<MembershipPurchaseOutcome>();
    foreach (var body in await outbox.PendingAsync(token).ConfigureAwait(false))
    {
      outcomes.Add(await VerifyAsync(body, false, token).ConfigureAwait(false));
    }

    return outcomes;
  }

  private async Task<MembershipPurchaseOutcome> VerifyAsync(
      NativeMembershipVerificationSubmission body,
      bool sheetRequested,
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
    var verification = await ResolveAsync(submitted, cancellationToken).ConfigureAwait(false);
    cancellationToken.ThrowIfCancellationRequested();
    return Outcome(
        body.IdempotencyKey,
        refusal: null,
        sheetRequested: sheetRequested,
        status: verification.Status,
        reason: verification.ReasonCode,
        replayed: submitted.Replayed);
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
