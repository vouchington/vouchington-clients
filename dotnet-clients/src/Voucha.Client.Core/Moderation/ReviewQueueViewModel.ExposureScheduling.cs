using Voucha.Client.Core.Api;

namespace Voucha.Client.Core.Moderation;

public sealed partial class ReviewQueueViewModel
{
  private CancellationTokenSource? cooldownRefreshCancellation;

  private void ScheduleCooldownRefresh(ModerationExposureState next)
  {
    CancelExposureSchedule();
    if (!next.InCooldown || next.CooldownEndsAt is not { } cooldownEndsAt) return;

    var cancellation = new CancellationTokenSource();
    cooldownRefreshCancellation = cancellation;
    _ = RefreshAfterCooldownAsync(
        Max(TimeSpan.FromSeconds(5), cooldownEndsAt - utcNow()),
        cancellation);
  }

  private async Task RefreshAfterCooldownAsync(
      TimeSpan wait,
      CancellationTokenSource cancellation)
  {
    try
    {
      await delay(wait, cancellation.Token).ConfigureAwait(true);
      if (cancellation.IsCancellationRequested) return;
      // An accepted concurrent response cancels this timer. A canceled read leaves it current.
      await QueueExposureRefreshAsync(cancellation.Token, isCooldownRefresh: true).ConfigureAwait(true);
    }
    catch (OperationCanceledException)
    {
    }
    finally
    {
      if (ReferenceEquals(cooldownRefreshCancellation, cancellation))
      {
        cooldownRefreshCancellation = null;
      }
      cancellation.Dispose();
    }
  }

  private void CancelExposureSchedule()
  {
    var cancellation = cooldownRefreshCancellation;
    cooldownRefreshCancellation = null;
    cancellation?.Cancel();
  }

  private static TimeSpan Max(TimeSpan left, TimeSpan right) =>
      left >= right ? left : right;
}
