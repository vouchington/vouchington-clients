namespace Voucha.Client.Core.LandingPages;

internal enum LandingPageAnalyticsProgress
{
  Idle,
  Computing,
  StillComputing,
}

/// <summary>
/// The bounded refresh of analytics that a worker is still computing, and the screen lifetime that
/// cancels it. A screen owns one, and each load replaces the previous sequence.
/// </summary>
internal sealed class LandingPageAnalyticsPolling(Func<TimeSpan, CancellationToken, Task>? delay) : IDisposable
{
  // The wait before each refetch, matching the web client.
  private static readonly TimeSpan[] Delays =
      [.. new[] { 2, 4, 8, 16, 30, 30 }.Select(seconds => TimeSpan.FromSeconds(seconds))];

  private readonly Func<TimeSpan, CancellationToken, Task> delay = delay ?? Task.Delay;
  private CancellationTokenSource? source;
  private bool isScreenOpen = true;

  /// <summary>A load began and nothing has cancelled it since.</summary>
  public bool IsActive => source is { IsCancellationRequested: false };

  public CancellationToken Begin(CancellationToken cancellationToken)
  {
    Cancel();
    source = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
    return source.Token;
  }

  public void Cancel()
  {
    source?.Cancel();
    source?.Dispose();
    source = null;
  }

  public void Open() => isScreenOpen = true;

  public void Close()
  {
    isScreenOpen = false;
    Cancel();
  }

  /// <summary>
  /// Waits and refetches while <paramref name="refetchIsPending"/> returns true. Returns
  /// <see cref="LandingPageAnalyticsProgress.StillComputing"/> after the last delay, and null when
  /// cancelled, when the screen is closed, or when the refetch ended the sequence itself.
  /// </summary>
  public async Task<LandingPageAnalyticsProgress?> PollAsync(
      Func<CancellationToken, Task<bool>> refetchIsPending,
      CancellationToken cancellationToken)
  {
    foreach (var wait in Delays)
    {
      if (!isScreenOpen || cancellationToken.IsCancellationRequested) return null;
      try
      {
        await delay(wait, cancellationToken).ConfigureAwait(true);
      }
      catch (OperationCanceledException)
      {
        return null;
      }

      if (cancellationToken.IsCancellationRequested) return null;
      if (!await refetchIsPending(cancellationToken).ConfigureAwait(true)) return null;
    }

    return cancellationToken.IsCancellationRequested ? null : LandingPageAnalyticsProgress.StillComputing;
  }

  public void Dispose() => Cancel();
}
