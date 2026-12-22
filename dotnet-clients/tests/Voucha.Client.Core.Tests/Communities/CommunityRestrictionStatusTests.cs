using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Communities;
using Voucha.Client.Core.Tests.Api;
using Xunit;
using static Voucha.Client.Core.Tests.Communities.CommunityDetailViewModelCoverageFixtures;

namespace Voucha.Client.Core.Tests.Communities;

public sealed class CommunityRestrictionStatusTests
{
  private const string ActiveFirst = "00000000-0000-7000-8000-000000000702";
  private const string ActiveSecond = "00000000-0000-7000-8000-000000000701";
  private const string Lifted = "00000000-0000-7000-8000-000000000602";
  private const string Expired = "00000000-0000-7000-8000-000000000601";

  [Theory]
  [InlineData(null, null)]
  [InlineData(CommunityRestrictionStatus.Active, "active")]
  [InlineData(CommunityRestrictionStatus.Past, "past")]
  public void EndpointSendsTheRequestedStatus(CommunityRestrictionStatus? status, string? expected)
  {
    var request = VouchaApiEndpoints.CommunityRestrictions("test-community", "cursor", status);

    Assert.Equal("cursor", request.Query["after"]);
    Assert.Equal(expected, request.Query.GetValueOrDefault("status"));
  }

  [Fact]
  public async Task ServiceForwardsTheStatusToTheApi()
  {
    var handler = new RecordingHandler(
        [new RecordedResponse(ApiFixtureLoader.LoadResponse("web.communities.restrictions.past"))]);
    var service = new ApiCommunitiesService(new VouchaApiClient(new HttpClient(handler)
    {
      BaseAddress = new Uri("https://api.test"),
    }));

    await service.FetchRestrictionsPageAsync(
        "test-community", CommunityRestrictionStatus.Past, "cursor", TestContext.Current.CancellationToken);

    Assert.Contains("status=past", Assert.Single(handler.Requests).PathAndQuery, StringComparison.Ordinal);
  }

  [Fact]
  public async Task ActiveIsTheDefaultAndEveryPageCarriesIt()
  {
    var service = new ScriptedCommunitiesService
    {
      RestrictionsHandler = (_, after) => Task.FromResult(
          after is null ? Page("active", "active-next") : Page("past", null)),
    };
    var viewModel = await LoadAsync(service);

    await viewModel.LoadMoreCommunityListAsync(TestContext.Current.CancellationToken);

    Assert.Equal(
        [(CommunityRestrictionStatus.Active, null), (CommunityRestrictionStatus.Active, "active-next")],
        service.RestrictionRequests);
    Assert.False(viewModel.HasMoreCommunityList);
  }

  [Fact]
  public async Task SwitchingTabsDropsRowsAndCursorAndKeepsServerOrder()
  {
    var service = new ScriptedCommunitiesService { RestrictionsHandler = ByStatus };
    var viewModel = await LoadAsync(service);
    Assert.Equal([ActiveFirst, ActiveSecond], viewModel.RestrictionRows.Select(row => row.Id));

    await viewModel.SelectRestrictionStatusAsync(
        CommunityRestrictionStatus.Past, TestContext.Current.CancellationToken);

    Assert.Equal((CommunityRestrictionStatus.Past, null), service.RestrictionRequests[^1]);
    Assert.Equal([Lifted, Expired], viewModel.RestrictionRows.Select(row => row.Id));
    Assert.Equal([Lifted, Expired], viewModel.Moderation.Select(row => row.Id));
    Assert.Equal(["lifted", "Expired"], viewModel.Moderation.Select(row => row.Subtitle));

    await viewModel.LoadMoreCommunityListAsync(TestContext.Current.CancellationToken);
    Assert.Equal((CommunityRestrictionStatus.Past, "past-next"), service.RestrictionRequests[^1]);
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task LateActiveContinuationIsIgnoredAfterSwitching(bool fails)
  {
    var late = new TaskCompletionSource<CommunityRestrictionsResponse>(
        TaskCreationOptions.RunContinuationsAsynchronously);
    var service = new ScriptedCommunitiesService
    {
      RestrictionsHandler = (status, after) => after is not null ? late.Task : ByStatus(status, after),
    };
    var viewModel = await LoadAsync(service);
    var loadMore = viewModel.LoadMoreCommunityListAsync(TestContext.Current.CancellationToken);

    await viewModel.SelectRestrictionStatusAsync(
        CommunityRestrictionStatus.Past, TestContext.Current.CancellationToken);
    if (fails) late.SetException(new HttpRequestException("late"));
    else late.SetResult(Page("active", "active-late"));
    await loadMore;

    Assert.Equal([Lifted, Expired], viewModel.RestrictionRows.Select(row => row.Id));
    Assert.False(viewModel.HasCommunityListPaginationError);
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task LateActiveFirstPageIsIgnoredAfterSwitching(bool fails)
  {
    var late = new TaskCompletionSource<CommunityRestrictionsResponse>(
        TaskCreationOptions.RunContinuationsAsynchronously);
    var service = new ScriptedCommunitiesService
    {
      RestrictionsHandler = (status, after) =>
          status == CommunityRestrictionStatus.Active ? late.Task : ByStatus(status, after),
    };
    SeedLoadResponseSet(service, CreateDetailResponse(hasMembership: true, hasPendingApplication: false));
    var viewModel = new CommunityDetailViewModel(
        service, new TestSessionStore(SessionSnapshotForTests.Authenticated));
    var initial = viewModel.LoadSurfaceAsync(
        "community-1", CommunityDetailSurfaceSection.Restrictions, TestContext.Current.CancellationToken);

    await viewModel.SelectRestrictionStatusAsync(
        CommunityRestrictionStatus.Past, TestContext.Current.CancellationToken);
    if (fails) late.SetException(new HttpRequestException("late"));
    else late.SetResult(Page("active", "active-late"));
    await initial;

    Assert.Equal([Lifted, Expired], viewModel.RestrictionRows.Select(row => row.Id));
    Assert.Equal([Lifted, Expired], viewModel.Moderation.Select(row => row.Id));
    Assert.False(viewModel.HasError);
    await viewModel.LoadMoreCommunityListAsync(TestContext.Current.CancellationToken);
    Assert.Equal((CommunityRestrictionStatus.Past, "past-next"), service.RestrictionRequests[^1]);
  }

  [Fact]
  public async Task EmptyPastListSaysSoOnlyOnceItHasLoaded()
  {
    var past = new TaskCompletionSource<CommunityRestrictionsResponse>(
        TaskCreationOptions.RunContinuationsAsynchronously);
    var service = new ScriptedCommunitiesService
    {
      RestrictionsHandler = (status, after) =>
          status == CommunityRestrictionStatus.Past ? past.Task : ByStatus(status, after),
    };
    var viewModel = await LoadAsync(service);
    var switching = viewModel.SelectRestrictionStatusAsync(
        CommunityRestrictionStatus.Past, TestContext.Current.CancellationToken);
    Assert.False(viewModel.ShowsNoPastRestrictions);
    Assert.Empty(viewModel.Moderation);
    Assert.False(viewModel.HasMoreCommunityList);

    past.SetResult(Page("active", null) with { Results = [] });
    await switching;

    Assert.True(viewModel.ShowsNoPastRestrictions);
  }

  [Fact]
  public async Task LiftIsOfferedForActiveRowsOnlyAndRefreshesTheList()
  {
    var service = new ScriptedCommunitiesService { RestrictionsHandler = ByStatus };
    var viewModel = await LoadAsync(service);
    await viewModel.SelectRestrictionStatusAsync(
        CommunityRestrictionStatus.Past, TestContext.Current.CancellationToken);
    Assert.False(viewModel.CanLiftRestrictions);
    Assert.False(await viewModel.LiftRestrictionAsync(Lifted, TestContext.Current.CancellationToken));

    await viewModel.SelectRestrictionStatusAsync(
        CommunityRestrictionStatus.Active, TestContext.Current.CancellationToken);
    Assert.True(viewModel.CanLiftRestrictions);
    var requests = service.RestrictionRequests.Count;
    Assert.True(await viewModel.LiftRestrictionAsync(ActiveFirst, TestContext.Current.CancellationToken));

    Assert.Equal(requests + 1, service.RestrictionRequests.Count);
    Assert.Equal((CommunityRestrictionStatus.Active, null), service.RestrictionRequests[^1]);
  }

  private static Task<CommunityRestrictionsResponse> ByStatus(CommunityRestrictionStatus status, string? after) =>
      Task.FromResult(status == CommunityRestrictionStatus.Active
          ? Page("active", after is null ? "active-next" : null)
          : Page("past", after is null ? "past-next" : null));

  private static CommunityRestrictionsResponse Page(string status, string? next)
  {
    var page = JsonSerializer.Deserialize<CommunityRestrictionsResponse>(
        ApiFixtureLoader.LoadResponse($"web.communities.restrictions.{status}"), VouchaApiJson.Options)!;
    return page with { PageInfo = new PageInfo(next, next is not null, null) };
  }

  private static async Task<CommunityDetailViewModel> LoadAsync(ScriptedCommunitiesService service)
  {
    SeedLoadResponseSet(service, CreateDetailResponse(hasMembership: true, hasPendingApplication: false));
    var viewModel = new CommunityDetailViewModel(
        service, new TestSessionStore(SessionSnapshotForTests.Authenticated));
    await viewModel.LoadSurfaceAsync(
        "community-1", CommunityDetailSurfaceSection.Restrictions, TestContext.Current.CancellationToken);
    return viewModel;
  }
}
