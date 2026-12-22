using Voucha.Client.Core.Api;
using Voucha.Client.Core.LandingPages;
using Xunit;

using static Voucha.Client.Core.Tests.LandingPages.LandingPageAnalyticsPendingFixtures;

namespace Voucha.Client.Core.Tests.LandingPages;

public sealed class LandingPageAnalyticsViewModelPendingTests
{
  [Fact]
  public async Task PollsWithBackoffUntilReady()
  {
    var delays = new RecordedDelays();
    var service = Service(Pending(), Pending(signups: 3), Ready());
    var viewModel = ViewModel(service, delays.WaitAsync);

    await LoadAsync(viewModel);

    Assert.Equal(RecordedDelays.Expected[..2], delays.Waits);
    Assert.True(viewModel.HasReadyAnalytics);
    Assert.Equal(18, viewModel.Analytics?.TotalVisits);
    Assert.False(viewModel.IsAnalyticsComputing);
  }

  [Fact]
  public async Task GivesUpAfterTheLastDelayAndReloadStartsAgain()
  {
    var delays = new RecordedDelays();
    var viewModel = ViewModel(Service(Pending(signups: 3)), delays.WaitAsync);

    await LoadAsync(viewModel);

    Assert.Equal(RecordedDelays.Expected, delays.Waits);
    Assert.True(viewModel.IsAnalyticsStillComputing);
    Assert.False(viewModel.HasReadyAnalytics);
    Assert.True(viewModel.CanReloadAnalytics);

    delays.Waits.Clear();
    await LoadAsync(viewModel);

    Assert.Equal(RecordedDelays.Expected, delays.Waits);
  }

  [Fact]
  public async Task FailedRefetchKeepsTheLastResponseAndShowsTheError()
  {
    var service = Service(Pending(signups: 3));
    service.AdminLandingPageAnalyticsFailureAfterFirst = new HttpRequestException("offline");
    var viewModel = ViewModel(service, new RecordedDelays().WaitAsync);

    await LoadAsync(viewModel);

    Assert.Equal(3, viewModel.Analytics?.ConversionFunnel.TotalSignups);
    Assert.Equal("offline", viewModel.ErrorMessage);
    Assert.False(viewModel.IsAnalyticsComputing);
    Assert.True(viewModel.CanReloadAnalytics);
  }

  [Fact]
  public async Task StoppingPollingCancelsTheWaitWithoutAnotherRequest()
  {
    var held = new HeldDelay();
    var service = Service(Pending(), Ready());
    var viewModel = ViewModel(service, held.WaitAsync);

    var load = LoadAsync(viewModel);
    await held.Started;
    Assert.True(viewModel.IsAnalyticsComputing);
    viewModel.StopAnalyticsPolling();
    await load;

    Assert.Equal(1, service.AdminLandingPageAnalyticsFetchCount);
    Assert.False(viewModel.HasReadyAnalytics);
  }

  private static RecordingLandingPagesService Service(params LandingPageAnalyticsResponse[] responses)
  {
    var service = new RecordingLandingPagesService();
    var page = service.DetailResponse.LandingPage;
    service.AdminLandingPageAnalyticsQueue = new(responses.Select(response =>
        new AdminLandingPageAnalyticsResponse(page, response.Analytics)));
    return service;
  }

  private static Voucha.Client.Core.LandingPages.LandingPageAnalyticsViewModel ViewModel(
      RecordingLandingPagesService service,
      Func<TimeSpan, CancellationToken, Task> delay) => new(service, delay: delay);

  private static Task LoadAsync(Voucha.Client.Core.LandingPages.LandingPageAnalyticsViewModel viewModel) =>
      viewModel.LoadAsync("alice", "links", TestContext.Current.CancellationToken);
}
