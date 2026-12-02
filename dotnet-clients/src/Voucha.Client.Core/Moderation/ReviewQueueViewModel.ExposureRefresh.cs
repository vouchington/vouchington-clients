namespace Voucha.Client.Core.Moderation;

public sealed partial class ReviewQueueViewModel
{
  private readonly object exposureRefreshSync = new();
  private Task exposureRefreshSettlement = Task.CompletedTask;

  private Task QueueExposureRefreshAsync(CancellationToken cancellationToken, bool isCooldownRefresh = false)
  {
    if (exposureService is null) return Task.CompletedTask;
    var requestedLifecycleVersion = Volatile.Read(ref exposureLifecycleVersion);
    lock (exposureRefreshSync)
    {
      var retryOnlyIfStale = !isCooldownRefresh && !exposureRefreshSettlement.IsCompleted;
      exposureRefreshSettlement = RunQueuedExposureRefreshAsync(
          exposureRefreshSettlement,
          requestedLifecycleVersion,
          retryOnlyIfStale,
          cancellationToken);
      return exposureRefreshSettlement;
    }
  }

  private async Task RunQueuedExposureRefreshAsync(
      Task precedingRefresh,
      long requestedLifecycleVersion,
      bool retryOnlyIfStale,
      CancellationToken cancellationToken)
  {
    await precedingRefresh.ConfigureAwait(true);
    if (cancellationToken.IsCancellationRequested ||
        requestedLifecycleVersion != Volatile.Read(ref exposureLifecycleVersion) ||
        retryOnlyIfStale && !isExposureStale)
    {
      return;
    }
    await FetchExposureAsync(cancellationToken).ConfigureAwait(true);
  }
}
