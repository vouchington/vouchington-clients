namespace Voucha.Client.Core.Auth;

public interface IAccountChangeConfirmation
{
  Task<AccountChangeProof> ConfirmAsync(
      Localization.UiMessageKey? description = null, CancellationToken cancellationToken = default);

  /// <summary>Captures the signed-in session now. The result stays true while it is still the live one.</summary>
  Func<bool> PinSession();
}

public sealed class AccountChangeProof(string token, Func<bool> isCurrent)
{
  private int consumed;

  public string Consume()
  {
    if (Interlocked.Exchange(ref consumed, 1) != 0 || !isCurrent() || string.IsNullOrWhiteSpace(token))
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
