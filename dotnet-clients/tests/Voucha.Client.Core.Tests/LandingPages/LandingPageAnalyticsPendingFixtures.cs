using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Tests.Api;

namespace Voucha.Client.Core.Tests.LandingPages;

internal static class LandingPageAnalyticsPendingFixtures
{
  public static LandingPageAnalyticsResponse Pending(int signups = 0)
  {
    var response = JsonSerializer.Deserialize<LandingPageAnalyticsResponse>(
        ApiFixtureLoader.LoadResponse("native.landing-page-analytics.pending"),
        VouchaApiJson.Options)!;
    var analytics = response.Analytics;
    return new(analytics with
    {
      ConversionFunnel = analytics.ConversionFunnel with { TotalSignups = signups },
    });
  }

  public static LandingPageAnalyticsResponse Ready(int visits = 18) => new(Pending().Analytics with
  {
    TotalVisits = visits,
    Status = "ready",
  });

  public static Func<string, CancellationToken, Task<LandingPageAnalyticsResponse>> InOrder(
      params LandingPageAnalyticsResponse[] responses)
  {
    var queue = new Queue<LandingPageAnalyticsResponse>(responses);
    return (_, _) => Task.FromResult(queue.Count > 1 ? queue.Dequeue() : queue.Peek());
  }
}

internal sealed class RecordedDelays
{
  public List<TimeSpan> Waits { get; } = [];

  public Task WaitAsync(TimeSpan wait, CancellationToken cancellationToken)
  {
    cancellationToken.ThrowIfCancellationRequested();
    Waits.Add(wait);
    return Task.CompletedTask;
  }

  public static TimeSpan[] Expected { get; } =
      [.. new[] { 2, 4, 8, 16, 30, 30 }.Select(seconds => TimeSpan.FromSeconds(seconds))];
}

/// <summary>A delay that never elapses on its own; only cancellation ends it.</summary>
internal sealed class HeldDelay
{
  private readonly TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);

  public Task Started => started.Task.WaitAsync(TimeSpan.FromSeconds(5));

  public Task WaitAsync(TimeSpan wait, CancellationToken cancellationToken)
  {
    started.TrySetResult();
    return Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
  }
}
