namespace Voucha.Client.Core.Auth;

/// <summary>
/// Shows one confirmation at a time, each bound to the session that asked for it. A request that
/// waited, or whose account changed before its dialog opened, is cancelled instead of rebound.
/// </summary>
public sealed class QueuedAccountChangeConfirmation : IDisposable
{
  private readonly SemaphoreSlim gate = new(1, 1);

  /// <param name="captureBinding">Reads the signed-in session's binding now.</param>
  /// <param name="present">Shows the dialog. It must bind to the reader it is given, not to its own.</param>
  /// <param name="cancellationToken">Abandons the wait for an earlier dialog.</param>
  public async Task<AccountChangeProof> ConfirmAsync(Func<string?> captureBinding,
      Func<Func<string?>, Task<AccountChangeProof>> present, CancellationToken cancellationToken)
  {
    ArgumentNullException.ThrowIfNull(captureBinding);
    ArgumentNullException.ThrowIfNull(present);
    // Read before anything waits: this is the account that asked.
    var origin = captureBinding() ?? throw new OperationCanceledException();
    string? Bound() => captureBinding() == origin ? origin : null;
    await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
    try
    {
      if (Bound() is null) throw new OperationCanceledException();
      return await present(Bound).ConfigureAwait(false);
    }
    finally
    {
      gate.Release();
    }
  }

  public static Func<bool> PinSession(Func<string?> captureBinding)
  {
    ArgumentNullException.ThrowIfNull(captureBinding);
    var origin = captureBinding();
    return () => origin is not null && captureBinding() == origin;
  }

  public void Dispose() => gate.Dispose();
}
