namespace Voucha.Client.Core.Auth;

internal sealed class EmailCodeCountdown(TimeProvider clock, Action changed, CancellationToken cancellationToken)
{
  private long started;
  private TimeSpan duration;
  private int revision;

  public int RemainingSeconds => duration == TimeSpan.Zero ? 0 :
      (int)Math.Clamp(Math.Ceiling((duration - clock.GetElapsedTime(started)).TotalSeconds), 0, int.MaxValue);

  public void Start(TimeSpan? resendAfter)
  {
    duration = resendAfter.GetValueOrDefault();
    started = clock.GetTimestamp();
    var current = ++revision;
    changed();
    if (RemainingSeconds > 0) _ = TickAsync(current);
  }

  private async Task TickAsync(int current)
  {
    try
    {
      while (RemainingSeconds > 0 && current == revision)
      {
        await Task.Delay(TimeSpan.FromSeconds(1), clock, cancellationToken).ConfigureAwait(true);
        if (current == revision && !cancellationToken.IsCancellationRequested) changed();
      }
    }
    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
    {
    }
  }
}
