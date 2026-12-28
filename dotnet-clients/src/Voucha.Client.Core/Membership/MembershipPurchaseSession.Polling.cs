using Voucha.Client.Core.Api;

namespace Voucha.Client.Core.NativeBilling;

public sealed partial class MembershipPurchaseSession
{
  [System.Diagnostics.CodeAnalysis.SuppressMessage(
      "Design",
      "CA1031:Do not catch general exception types",
      Justification = "One intent retry covers any non-cancellation transport failure.")]
  private async Task<MembershipIntentSubmission> CreateIntentAsync(
      NativeMembershipIntentBody body,
      CancellationToken cancellationToken)
  {
    try
    {
      return await transport.CreateIntentAsync(body, cancellationToken).ConfigureAwait(false);
    }
    catch (OperationCanceledException)
    {
      throw;
    }
    catch (Exception)
    {
      cancellationToken.ThrowIfCancellationRequested();
      return await transport.CreateIntentAsync(body, cancellationToken).ConfigureAwait(false);
    }
  }

  [System.Diagnostics.CodeAnalysis.SuppressMessage(
      "Design",
      "CA1031:Do not catch general exception types",
      Justification = "One verification retry covers any non-cancellation transport failure.")]
  private async Task<MembershipVerificationSubmissionResult> SubmitAsync(
      NativeMembershipVerificationSubmission body,
      CancellationToken cancellationToken)
  {
    try
    {
      return await transport.SubmitVerificationAsync(body, cancellationToken).ConfigureAwait(false);
    }
    catch (OperationCanceledException)
    {
      throw;
    }
    catch (Exception)
    {
      cancellationToken.ThrowIfCancellationRequested();
      return await transport.SubmitVerificationAsync(body, cancellationToken).ConfigureAwait(false);
    }
  }

  private async Task<NativeMembershipVerification> ResolveAsync(
      MembershipVerificationSubmissionResult submitted,
      CancellationToken cancellationToken)
  {
    var initial = submitted.Verification.Verification;
    if (MembershipVerificationPolling.IsTerminal(initial.Status, initial.ReasonCode))
    {
      await RefreshMembershipAsync(cancellationToken).ConfigureAwait(false);
      return initial;
    }

    return await PollAsync(initial.Id, initial.Provider, cancellationToken).ConfigureAwait(false);
  }

  /// <summary>Resume an accepted verification only if the current account still reports it as pending.</summary>
  public async Task<NativeMembershipVerification?> ResumePendingAsync(string id, CancellationToken cancellationToken)
  {
    ArgumentException.ThrowIfNullOrWhiteSpace(id);
    using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(accountLifetime, cancellationToken);
    var token = lifetime.Token;
    token.ThrowIfCancellationRequested();
    var current = await transport.MembershipAsync(token).ConfigureAwait(false);
    token.ThrowIfCancellationRequested();
    var pending = current.Pending.Verifications.SingleOrDefault(item => item.Id == id);
    if (pending is null || MembershipVerificationPolling.IsTerminal(pending.Status, pending.ReasonCode))
    {
      return null;
    }

    var result = await PollAsync(id, pending.Provider, token).ConfigureAwait(false);
    token.ThrowIfCancellationRequested();
    return result;
  }

  private async Task<NativeMembershipVerification> PollAsync(string id, string provider, CancellationToken cancellationToken)
  {
    var attempt = 0;
    while (true)
    {
      cancellationToken.ThrowIfCancellationRequested();
      var update = signals.NextUpdate;
      var status = (await transport.VerificationAsync(id, cancellationToken).ConfigureAwait(false)).Verification;
      cancellationToken.ThrowIfCancellationRequested();
      if (status.Id != id || status.Provider != provider)
      {
        throw new InvalidDataException("Unexpected membership verification status.");
      }

      if (MembershipVerificationPolling.IsTerminal(status.Status, status.ReasonCode))
      {
        await RefreshMembershipAsync(cancellationToken).ConfigureAwait(false);
        return status;
      }

      var delay = MembershipVerificationPolling.Delay(attempt);
      attempt = Math.Min(attempt + 1, MembershipVerificationPolling.LastStep);
      if (!update.IsCompleted)
      {
        await WaitForUpdateAsync(update, delay, cancellationToken).ConfigureAwait(false);
      }
    }
  }

  private async Task WaitForUpdateAsync(Task update, TimeSpan delay, CancellationToken cancellationToken)
  {
    using var timer = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
    var sleep = clock.SleepAsync(delay, timer.Token);
    if (await Task.WhenAny(sleep, update).ConfigureAwait(false) == update)
    {
      await timer.CancelAsync().ConfigureAwait(false);
    }

    try
    {
      await sleep.ConfigureAwait(false);
    }
    catch (OperationCanceledException) when (timer.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
    {
      // A foreground or store signal retired the delay. The next read still uses the account token.
    }
  }

  private async Task RefreshMembershipAsync(CancellationToken cancellationToken)
  {
    _ = await MembershipHintAsync(cancellationToken).ConfigureAwait(false);
  }

  [System.Diagnostics.CodeAnalysis.SuppressMessage(
      "Design",
      "CA1031:Do not catch general exception types",
      Justification = "A failed membership read keeps a terminal verification and continues pending polling.")]
  private async Task<NativeMembershipOverview?> MembershipHintAsync(CancellationToken cancellationToken)
  {
    try
    {
      return await transport.MembershipAsync(cancellationToken).ConfigureAwait(false);
    }
    catch (OperationCanceledException)
    {
      throw;
    }
    catch (Exception)
    {
      return null;
    }
  }
}
