namespace Voucha.Client.Core.Auth;

public interface IAccountChangeConfirmation
{
  Task<AccountChangeProof> ConfirmAsync(
      Localization.UiMessageKey? description = null, CancellationToken cancellationToken = default);

  /// <summary>Captures the signed-in session now. The result stays true while it is still the live one.</summary>
  Func<bool> PinSession();
}

public sealed class AccountChangeProof(string token, Func<bool> isCurrent,
    int? lifetimeSeconds = null, TimeProvider? clock = null, long? requestStarted = null, long? dialogStarted = null)
{
  private int consumed;
  private readonly TimeProvider time = clock ?? TimeProvider.System;
  private readonly long requested = requestStarted ?? (clock ?? TimeProvider.System).GetTimestamp();

  internal bool RegistrationExpired =>
      (dialogStarted is long start && time.GetElapsedTime(start) >= TimeSpan.FromMinutes(5)) ||
      (lifetimeSeconds is > 0 && time.GetElapsedTime(requested) >= TimeSpan.FromSeconds(lifetimeSeconds.Value));

  internal bool CanResumeRegistration => lifetimeSeconds is > 0 && Volatile.Read(ref consumed) == 0 &&
      !RegistrationExpired && isCurrent();

  public string Consume()
  {
    if (Interlocked.Exchange(ref consumed, 1) != 0 || RegistrationExpired || !isCurrent() || string.IsNullOrWhiteSpace(token))
      throw new OperationCanceledException();
    return token;
  }
}

internal sealed class UnavailableAccountChangeConfirmation : IAccountChangeConfirmation
{
  public Task<AccountChangeProof> ConfirmAsync(
      Localization.UiMessageKey? description = null, CancellationToken cancellationToken = default) =>
      Task.FromException<AccountChangeProof>(new OperationCanceledException(cancellationToken));

  // Nothing can be confirmed or sent, so there is no session to lose.
  public Func<bool> PinSession() => static () => true;
}
