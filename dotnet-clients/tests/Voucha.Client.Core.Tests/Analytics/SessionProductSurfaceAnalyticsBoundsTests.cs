using Voucha.Client.Core.Analytics;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Tests.LandingPages;
using Xunit;

namespace Voucha.Client.Core.Tests.Analytics;

public sealed class SessionProductSurfaceAnalyticsBoundsTests
{
  [Fact]
  public async Task AtMostFourInFlightSignalsDropOverloadWithoutBacklogAndReleaseFailedSlots()
  {
    var handler = new PendingHandler();
    using var http = new HttpClient(handler) { BaseAddress = new("https://api.test") };
    var analytics = new SessionProductSurfaceAnalytics(new VouchaApiClient(http), new PublicLandingSession(), _ => Task.CompletedTask);
    var tasks = new List<Task>();
    for (var index = 0; index < 4; index++)
    {
      analytics.RecordLandingPageClick("00000000-0000-7000-8000-000000000001", new("00000000-0000-7000-8000-000000000002"));
      tasks.Add(analytics.LastDispatch);
    }
    for (var index = 0; index < 20; index++) analytics.RecordLandingPageVisit("00000000-0000-7000-8000-000000000001");
    Assert.Equal(4, handler.Started);
    Assert.All(tasks, task => Assert.False(task.IsCompleted));
    handler.Release.SetResult();
    await Task.WhenAll(tasks).WaitAsync(TestContext.Current.CancellationToken);
    Assert.Equal(4, handler.Started);
    analytics.RecordLandingPageClick("00000000-0000-7000-8000-000000000001", new("00000000-0000-7000-8000-000000000003"));
    await analytics.LastDispatch.WaitAsync(TestContext.Current.CancellationToken);
    Assert.Equal(5, handler.Started);
  }

  [Fact]
  public async Task AccountChangeCancelsInFlightSignalAndSignedOutDoesNotReplaceIt()
  {
    var handler = new PendingHandler();
    using var http = new HttpClient(handler) { BaseAddress = new("https://api.test") };
    var session = new PublicLandingSession();
    var analytics = new SessionProductSurfaceAnalytics(new VouchaApiClient(http), session, _ => Task.CompletedTask);
    analytics.RecordLandingPageVisit("00000000-0000-7000-8000-000000000001");
    var dispatch = analytics.LastDispatch;
    session.Set(null);
    await dispatch.WaitAsync(TestContext.Current.CancellationToken);
    Assert.True(handler.CancellationObserved);
    analytics.RecordLandingPageClick("00000000-0000-7000-8000-000000000001", new("00000000-0000-7000-8000-000000000002"));
    Assert.Equal(1, handler.Started);
    session.Set("next-account");
    analytics.RecordLandingPageVisit("00000000-0000-7000-8000-000000000001");
    handler.Release.SetResult();
    await analytics.LastDispatch.WaitAsync(TestContext.Current.CancellationToken);
    Assert.Equal(2, handler.Started);
  }

  [Fact]
  public async Task CapturedSessionCallbackAfterDeliveryCompletionCannotCancelDisposedSource()
  {
    var handler = new PendingHandler();
    using var http = new HttpClient(handler) { BaseAddress = new("https://api.test") };
    var session = new PublicLandingSession();
    var analytics = new SessionProductSurfaceAnalytics(new VouchaApiClient(http), session, _ => Task.CompletedTask);
    analytics.RecordLandingPageVisit("00000000-0000-7000-8000-000000000001");
    var captured = session.CaptureChanges();
    Assert.NotNull(captured);
    handler.Release.SetResult();
    await analytics.LastDispatch.WaitAsync(TestContext.Current.CancellationToken);
    captured(session, new SessionChangedEventArgs(SessionSnapshot.Anonymous));
    analytics.RecordLandingPageClick("00000000-0000-7000-8000-000000000001", new("00000000-0000-7000-8000-000000000002"));
    await analytics.LastDispatch.WaitAsync(TestContext.Current.CancellationToken);
    Assert.Equal(2, handler.Started);
    Assert.False(handler.CancellationObserved);
  }

  [Fact]
  public async Task AccountChangeDropsAWaitingBatchEvenWhenTheSameAccountSignsBackIn()
  {
    var handler = new PendingHandler();
    using var http = new HttpClient(handler) { BaseAddress = new("https://api.test") };
    var session = new PublicLandingSession();
    var flush = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var analytics = new SessionProductSurfaceAnalytics(new VouchaApiClient(http), session, token => flush.Task.WaitAsync(token));
    analytics.RecordLandingPageVisit("00000000-0000-7000-8000-000000000001");
    var dispatch = analytics.LastDispatch;
    session.Set(null);
    session.Set("viewer-1");
    flush.SetResult();
    await dispatch.WaitAsync(TestContext.Current.CancellationToken);
    Assert.Equal(0, handler.Started);
  }

  private sealed class PendingHandler : HttpMessageHandler
  {
    public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public int Started { get; private set; }
    public bool CancellationObserved { get; private set; }
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      Started++;
      try { await Release.Task.WaitAsync(cancellationToken); }
      catch (OperationCanceledException) { CancellationObserved = true; throw; }
      throw new HttpRequestException("dropped failure");
    }
  }
}
