using Voucha.Client.Core.Api;
using Voucha.Client.Core.LandingPages;
using Xunit;

using static Voucha.Client.Core.Tests.LandingPages.LandingPageAnalyticsPendingFixtures;

namespace Voucha.Client.Core.Tests.LandingPages;

public sealed class LandingPagesViewModelPendingAnalyticsTests
{
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task ForbiddenOnInitialRequestOrPollShowsOnlyTheUpgradeNotice(bool poll)
  {
    var calls = 0;
    var service = Service((_, _) => ++calls == 1 && poll
        ? Task.FromResult(Pending(signups: 3))
        : throw new VouchaApiException(System.Net.HttpStatusCode.Forbidden, null));
    using var model = await LoadedAsync(service, new RecordedDelays().WaitAsync);

    await model.LoadSelectedAnalyticsAsync(TestContext.Current.CancellationToken);

    Assert.Equal(poll ? 2 : 1, calls);
    Assert.True(model.IsAnalyticsPaidAccessRequired);
    Assert.False(model.HasSelectedPageAnalyticsError);
    Assert.False(model.ShowsSelectedPageAnalyticsValues);
    Assert.False(model.IsAnalyticsComputing);
    Assert.False(model.IsLoadingAnalytics);
    Assert.Null(model.SelectedPageAnalytics);
  }

  [Fact]
  public async Task RowAnalyticsPreservesEditorDraftAndIgnoresLateForbiddenResponse()
  {
    var late = new TaskCompletionSource<LandingPageAnalyticsResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
    var service = Service((id, _) => id == "page-2" ? Task.FromResult(Ready()) : late.Task);
    using var model = await LoadedAsync(service, new RecordedDelays().WaitAsync);
    model.Title = "Editing";
    var load = model.LoadSelectedAnalyticsAsync(TestContext.Current.CancellationToken);
    Assert.True(model.IsLoadingAnalytics);
    await model.LoadAnalyticsAsync(model.Pages[1], TestContext.Current.CancellationToken);
    late.SetException(new VouchaApiException(System.Net.HttpStatusCode.Forbidden, null));
    await load;

    Assert.Equal("page-2", model.AnalyticsPage?.Id);
    Assert.Equal("page-1", model.SelectedPage?.Id);
    Assert.Equal("Editing", model.Title);
    Assert.Equal(18, model.SelectedPageAnalytics?.TotalVisits);
    Assert.False(model.IsAnalyticsPaidAccessRequired);
  }

  [Fact]
  public async Task PollsWithBackoffUntilReady()
  {
    var delays = new RecordedDelays();
    var service = Service(InOrder(Pending(), Pending(signups: 3), Ready()));
    var viewModel = await LoadedAsync(service, delays.WaitAsync);

    await viewModel.LoadSelectedAnalyticsAsync(TestContext.Current.CancellationToken);

    Assert.Equal(RecordedDelays.Expected[..2], delays.Waits);
    Assert.Equal(18, viewModel.SelectedPageAnalytics?.TotalVisits);
    Assert.True(viewModel.ShowsSelectedPageAnalyticsValues);
    Assert.False(viewModel.IsAnalyticsComputing);
    Assert.False(viewModel.CanReloadAnalytics);
  }

  [Fact]
  public async Task PendingShowsComputingInsteadOfValuesEvenWithSignups()
  {
    var held = new HeldDelay();
    var viewModel = await LoadedAsync(Service(InOrder(Pending(signups: 3))), held.WaitAsync);

    var load = viewModel.LoadSelectedAnalyticsAsync(TestContext.Current.CancellationToken);
    await held.Started;

    Assert.True(viewModel.IsAnalyticsComputing);
    Assert.False(viewModel.IsAnalyticsStillComputing);
    Assert.False(viewModel.ShowsSelectedPageAnalyticsValues);
    Assert.True(viewModel.HasSelectedPageAnalyticsSection);
    viewModel.StopAnalyticsPolling();
    await load;
  }

  [Fact]
  public async Task GivesUpAfterTheLastDelayAndReloadStartsAgain()
  {
    var delays = new RecordedDelays();
    var viewModel = await LoadedAsync(Service(InOrder(Pending())), delays.WaitAsync);

    await viewModel.LoadSelectedAnalyticsAsync(TestContext.Current.CancellationToken);

    Assert.Equal(RecordedDelays.Expected, delays.Waits);
    Assert.True(viewModel.IsAnalyticsStillComputing);
    Assert.False(viewModel.IsAnalyticsComputing);
    Assert.False(viewModel.ShowsSelectedPageAnalyticsValues);
    Assert.True(viewModel.CanReloadAnalytics);

    delays.Waits.Clear();
    await viewModel.LoadSelectedAnalyticsAsync(TestContext.Current.CancellationToken);

    Assert.Equal(RecordedDelays.Expected, delays.Waits);
  }

  [Fact]
  public async Task FailedRefetchKeepsTheLastResponseAndShowsTheError()
  {
    var calls = 0;
    var delays = new RecordedDelays();
    var service = Service((_, _) => calls++ == 0
        ? Task.FromResult(Pending(signups: 3))
        : throw new HttpRequestException("offline"));
    var viewModel = await LoadedAsync(service, delays.WaitAsync);

    await viewModel.LoadSelectedAnalyticsAsync(TestContext.Current.CancellationToken);

    Assert.Single(delays.Waits);
    Assert.Equal(3, viewModel.SelectedPageAnalytics?.ConversionFunnel.TotalSignups);
    Assert.Equal("offline", viewModel.SelectedPageAnalyticsError);
    Assert.False(viewModel.IsAnalyticsComputing);
    Assert.False(viewModel.IsAnalyticsStillComputing);
    Assert.True(viewModel.CanReloadAnalytics);
  }

  [Fact]
  public async Task StoppingPollingCancelsTheWaitWithoutAnotherRequest()
  {
    var calls = 0;
    var held = new HeldDelay();
    var service = Service((_, _) => { calls++; return Task.FromResult(Pending()); });
    var viewModel = await LoadedAsync(service, held.WaitAsync);

    var load = viewModel.LoadSelectedAnalyticsAsync(TestContext.Current.CancellationToken);
    await held.Started;
    viewModel.StopAnalyticsPolling();
    await load;

    Assert.Equal(1, calls);
    Assert.False(viewModel.IsAnalyticsStillComputing);
  }

  [Fact]
  public async Task NeitherPollsAfterTheScreenClosesNorBeforeItResumes()
  {
    var delays = new RecordedDelays();
    var viewModel = await LoadedAsync(Service(InOrder(Pending(), Ready())), delays.WaitAsync);
    viewModel.StopAnalyticsPolling();

    await viewModel.LoadSelectedAnalyticsAsync(TestContext.Current.CancellationToken);

    Assert.Empty(delays.Waits);
    viewModel.ResumeAnalyticsPolling();
    await viewModel.LoadSelectedAnalyticsAsync(TestContext.Current.CancellationToken);
    Assert.True(viewModel.ShowsSelectedPageAnalyticsValues);
  }

  [Fact]
  public async Task SelectingAnotherPageCancelsPollingAndIgnoresTheLateResponse()
  {
    var calls = 0;
    var late = new TaskCompletionSource<LandingPageAnalyticsResponse>(
        TaskCreationOptions.RunContinuationsAsynchronously);
    var service = Service((_, _) => calls++ == 0 ? Task.FromResult(Pending()) : late.Task);
    var viewModel = await LoadedAsync(service, new RecordedDelays().WaitAsync);

    var load = viewModel.LoadSelectedAnalyticsAsync(TestContext.Current.CancellationToken);
    service.DetailResponse = new LandingPageDetailResponse(Page("page-2")) { ItemLimit = 100 };
    await viewModel.SelectPageAsync("page-2", TestContext.Current.CancellationToken);
    late.SetResult(Ready());
    await load;

    Assert.Equal(2, calls);
    Assert.Null(viewModel.SelectedPageAnalytics);
    Assert.False(viewModel.IsAnalyticsComputing);
    Assert.False(viewModel.IsAnalyticsStillComputing);
  }

  private static RecordingLandingPagesService Service(
      Func<string, CancellationToken, Task<LandingPageAnalyticsResponse>> analytics) => new()
      {
        PagesResponse = new LandingPagesResponse([Page("page-1"), Page("page-2")], new PageInfo(null, false, null)),
        CandidatesResponse = new LandingPageCandidatesResponse(new LandingPageCandidates(false, [], [], [])) { ItemLimit = 100, PageInfo = new(null, false, null) },
        DetailResponse = new LandingPageDetailResponse(Page("page-1")) { ItemLimit = 100 },
        MyLandingPageAnalyticsHandler = analytics,
      };

  private static async Task<Voucha.Client.Core.LandingPages.LandingPagesViewModel> LoadedAsync(
      RecordingLandingPagesService service,
      Func<TimeSpan, CancellationToken, Task> delay)
  {
    var viewModel = new Voucha.Client.Core.LandingPages.LandingPagesViewModel(service, delay: delay);
    await viewModel.LoadAsync(TestContext.Current.CancellationToken);
    return viewModel;
  }

  private static LandingPage Page(string id) =>
      new(id, "user-1", id, null, id, id == "page-1", DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch);
}
