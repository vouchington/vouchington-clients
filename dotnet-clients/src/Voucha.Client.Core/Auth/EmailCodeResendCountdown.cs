using Voucha.Client.Core.Api;

namespace Voucha.Client.Core.Auth;

/// <summary>
/// Resend countdown for the address a code was last sent to. It stores a deadline rather than a
/// tick count, so the remaining time stays right after the app was in the background. The tick
/// only announces that the time changed.
/// </summary>
internal sealed class EmailCodeResendCountdown(TimeProvider clock, Action changed) : IDisposable
{
  private static readonly TimeSpan Maximum = TimeSpan.FromDays(1);
  private string address = string.Empty;
  private TimeSpan wait;
  private DateTimeOffset deadline;
  private bool recentlySent;
  private bool suspended;
  private CancellationTokenSource? ticking;

  public void Record(EmailCodeSendResult result, string sentTo)
  {
    Stop();
    address = sentTo.Trim();
    recentlySent = result.RecentlySent;
    var requested = result.ResendAfter.GetValueOrDefault();
    wait = requested <= TimeSpan.Zero ? TimeSpan.Zero : requested < Maximum ? requested : Maximum;
    deadline = clock.GetUtcNow() + wait;
    Start();
  }

  public int RemainingSeconds(string forAddress) => IsFor(forAddress) ? Remaining() : 0;

  public bool IsRecentlySent(string toAddress) => recentlySent && IsFor(toAddress);

  /// <summary>Holds the tick, including for a send that finishes later, until <see cref="Resume"/>.</summary>
  public void Suspend()
  {
    suspended = true;
    Stop();
  }

  public void Resume()
  {
    suspended = false;
    Start();
  }

  private void Start()
  {
    if (suspended || ticking is not null || Remaining() == 0) return;
    ticking = new CancellationTokenSource();
    _ = TickAsync(ticking);
  }

  public void Stop()
  {
    ticking?.Cancel();
    ticking?.Dispose();
    ticking = null;
  }

  public void Dispose()
  {
    ticking?.Cancel();
    ticking?.Dispose();
    ticking = null;
  }

  private bool IsFor(string other) => string.Equals(address, other.Trim(), StringComparison.OrdinalIgnoreCase);

  // Capped at the original wait so a clock set backwards cannot lengthen it.
  private int Remaining() =>
      (int)Math.Ceiling(Math.Clamp((deadline - clock.GetUtcNow()).TotalSeconds, 0, wait.TotalSeconds));

  private async Task TickAsync(CancellationTokenSource owner)
  {
    var token = owner.Token;
    try
    {
      while (Remaining() > 0)
      {
        await Task.Delay(TimeSpan.FromSeconds(1), clock, token).ConfigureAwait(true);
        if (token.IsCancellationRequested) return;
        changed();
      }
    }
    catch (OperationCanceledException) when (token.IsCancellationRequested)
    {
      // Stopped: the screen went away or a newer send replaced this countdown.
    }
    finally
    {
      // A countdown that ran out releases its own source; Stop has already released a stopped one.
      if (ReferenceEquals(ticking, owner)) Stop();
    }
  }
}
