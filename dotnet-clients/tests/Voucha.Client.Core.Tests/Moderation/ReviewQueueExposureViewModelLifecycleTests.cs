using Voucha.Client.Core.Api;
using Voucha.Client.Core.Moderation;
using Xunit;

namespace Voucha.Client.Core.Tests.Moderation;

public sealed partial class ReviewQueueExposureViewModelTests
{
  [Fact]
  public async Task EarlyCooldownRefreshKeepsCountVisibleAndChecksAgainUntilServerCooldownEnds()
  {
    var cooldownEnd = DateTimeOffset.UnixEpoch.AddMinutes(1);
    var exposure = new ExposureService(
        Exposure(inCooldown: true, cooldownEndsAt: cooldownEnd) with { Count = 10 },
        Exposure(inCooldown: true, cooldownEndsAt: cooldownEnd) with { Count = 11 },
        Exposure());
    var firstWake = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var secondWake = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var waits = new List<TimeSpan>();
    using var viewModel = new ReviewQueueViewModel(
        new QueueService([Post("sensitive", true, Image("image-1"))]),
        exposure,
        new AppConfig(new Uri("https://api.test")),
        localization: null,
        localeController: null,
        utcNow: () => cooldownEnd.AddSeconds(30),
        delay: (wait, token) =>
        {
          waits.Add(wait);
          return (waits.Count == 1 ? firstWake : secondWake).Task.WaitAsync(token);
        });
    var cancellationToken = TestContext.Current.CancellationToken;
    await viewModel.LoadAsync(cancellationToken);
    Assert.Single(waits);
    Assert.True(viewModel.HasExposureReviewedCount);

    var earlyRefreshSettled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var expiryRefreshSettled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var countHiddenBeforeExpiry = false;
    viewModel.PropertyChanged += (_, args) =>
    {
      if (args.PropertyName == nameof(viewModel.HasExposureReviewedCount) &&
          exposure.FetchCount < 3 && !viewModel.HasExposureReviewedCount)
        countHiddenBeforeExpiry = true;
      if (args.PropertyName != nameof(viewModel.Items) || viewModel.Items.Single().IsRevealAvailable == false)
        return;
      if (exposure.FetchCount == 2) earlyRefreshSettled.TrySetResult();
      if (exposure.FetchCount == 3) expiryRefreshSettled.TrySetResult();
    };

    firstWake.SetResult();
    await earlyRefreshSettled.Task.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
    Assert.Equal(2, waits.Count);
    Assert.True(waits[1] > TimeSpan.Zero);
    Assert.False(countHiddenBeforeExpiry);
    Assert.Equal("Sensitive items revealed this hour: 11", viewModel.ExposureReviewedCount);
    Assert.False(Assert.Single(viewModel.Items).CanRevealMedia);

    secondWake.SetResult();
    await expiryRefreshSettled.Task.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
    Assert.Null(viewModel.ExposureReviewedCount);
    Assert.True(Assert.Single(viewModel.Items).CanRevealMedia);
    Assert.Equal(2, waits.Count);
  }

  [Fact]
  public async Task CooldownTimerStillRefreshesAfterAnOverlappingReadIsCanceled()
  {
    var cancellationToken = TestContext.Current.CancellationToken;
    await Task.Run(async () =>
    {
      // Completing the wake inline queues the timer before the overlapping read can settle.
      var timer = new TaskCompletionSource();
      var overlappingRead = new TaskCompletionSource<ModerationExposureResponse>();
      var expiryRefreshSettled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
      var exposure = new ExposureService(
          Exposure(inCooldown: true, cooldownEndsAt: DateTimeOffset.UnixEpoch.AddMinutes(1)),
          overlappingRead.Task,
          Exposure());
      using var viewModel = Create(exposure, (_, _) => timer.Task,
          Post("sensitive", true, Image("image-1")));
      await viewModel.LoadAsync(cancellationToken);
      using var overlappingCancellation = new CancellationTokenSource();
      var refresh = viewModel.RefreshExposureAsync(overlappingCancellation.Token);
      Assert.Equal(2, exposure.FetchCount);
      viewModel.PropertyChanged += (_, args) =>
      {
        if (args.PropertyName == nameof(viewModel.Items) && viewModel.Items.Single().CanRevealMedia)
          expiryRefreshSettled.TrySetResult();
      };

      timer.SetResult();
      Assert.True(viewModel.HasExposureReviewedCount);
      overlappingCancellation.Cancel();
      overlappingRead.SetResult(new ModerationExposureResponse(Exposure()));
      await refresh;

      await expiryRefreshSettled.Task.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
      Assert.Equal(3, exposure.FetchCount);
      Assert.False(viewModel.HasExposureReviewedCount);
    }, cancellationToken);
  }

  [Fact]
  public async Task ExposureCountRendersOnlyDuringFreshCooldown()
  {
    var cooldownEnd = DateTimeOffset.UnixEpoch.AddMinutes(5);
    var exposure = new ExposureService(
        Exposure() with { Count = 7 },
        Exposure(inCooldown: true, cooldownEndsAt: cooldownEnd) with { Count = 10 },
        Exposure(inCooldown: true, cooldownEndsAt: cooldownEnd) with { Count = 83, CountCapped = true },
        new HttpRequestException("offline"));
    var delay = new ControlledDelay();
    using var viewModel = Create(exposure, delay.Invoke, Post("sensitive", true, Image("image-1")));
    var cancellationToken = TestContext.Current.CancellationToken;
    Assert.False(viewModel.HasExposureReviewedCount);

    await viewModel.LoadAsync(cancellationToken);
    Assert.False(viewModel.HasExposureReviewedCount);
    Assert.True(Assert.Single(viewModel.Items).CanRevealMedia);

    await viewModel.RefreshExposureAsync(cancellationToken);
    Assert.True(viewModel.HasExposureReviewedCount);
    Assert.Equal("Sensitive items revealed this hour: 10", viewModel.ExposureReviewedCount);

    await viewModel.RefreshExposureAsync(cancellationToken);
    Assert.Equal("Sensitive items revealed this hour: 83+", viewModel.ExposureReviewedCount);
    Assert.False(Assert.Single(viewModel.Items).CanRevealMedia);

    await viewModel.RefreshExposureAsync(cancellationToken);
    Assert.False(viewModel.HasExposureReviewedCount);
    Assert.Null(viewModel.ExposureReviewedCount);
  }

  [Fact]
  public async Task RapidReappearanceQueuesExposureRefreshUntilCanceledRequestSettles()
  {
    var exposure = new PageLifecycleExposureService();
    var viewModel = new ReviewQueueViewModel(
        new QueueService([Post("sensitive", true, Image("image-1"))]),
        exposure,
        new AppConfig(new Uri("https://api.test")));
    await viewModel.LoadAsync(TestContext.Current.CancellationToken);
    using var oldPage = new CancellationTokenSource();

    var staleRefresh = viewModel.RefreshExposureAsync(oldPage.Token);
    await exposure.StaleGetStarted.Task;
    viewModel.CancelExposureOperations();
    oldPage.Cancel();
    var resumedRefresh = viewModel.ResumeAsync(TestContext.Current.CancellationToken);

    Assert.False(resumedRefresh.IsCompleted);
    Assert.Equal(2, exposure.FetchCount);
    exposure.CompleteStaleGet();
    await Task.WhenAll(staleRefresh, resumedRefresh);

    var resumed = Assert.Single(viewModel.Items);
    Assert.Equal(3, exposure.FetchCount);
    Assert.False(resumed.IsExposureStale);
    Assert.True(resumed.IsInExposureCooldown);
    Assert.False(resumed.CanRevealMedia);
  }

  [Fact]
  public async Task SameLifecycleWaiterRetriesCanceledRefreshOnlyWhileStateIsStale()
  {
    var exposure = new PageLifecycleExposureService();
    var viewModel = new ReviewQueueViewModel(
        new QueueService([Post("sensitive", true, Image("image-1"))]),
        exposure,
        new AppConfig(new Uri("https://api.test")));
    await viewModel.LoadAsync(TestContext.Current.CancellationToken);
    viewModel.CancelExposureOperations();
    using var canceledCaller = new CancellationTokenSource();

    var canceledRefresh = viewModel.RefreshExposureAsync(canceledCaller.Token);
    await exposure.StaleGetStarted.Task;
    canceledCaller.Cancel();
    var validRefresh = viewModel.RefreshExposureAsync(TestContext.Current.CancellationToken);

    Assert.Equal(2, exposure.FetchCount);
    exposure.CompleteStaleGet();
    await Task.WhenAll(canceledRefresh, validRefresh);

    Assert.Equal(3, exposure.FetchCount);
    Assert.False(Assert.Single(viewModel.Items).IsExposureStale);
  }

  [Fact]
  public async Task SameLifecycleWaiterSkipsDuplicateAfterSuccessfulRefresh()
  {
    var exposure = new PageLifecycleExposureService();
    var viewModel = new ReviewQueueViewModel(
        new QueueService([Post("sensitive", true, Image("image-1"))]),
        exposure,
        new AppConfig(new Uri("https://api.test")));
    await viewModel.LoadAsync(TestContext.Current.CancellationToken);

    var first = viewModel.RefreshExposureAsync(TestContext.Current.CancellationToken);
    await exposure.StaleGetStarted.Task;
    var waiter = viewModel.RefreshExposureAsync(TestContext.Current.CancellationToken);
    exposure.CompleteStaleGet();
    await Task.WhenAll(first, waiter);

    Assert.Equal(2, exposure.FetchCount);
  }
}
