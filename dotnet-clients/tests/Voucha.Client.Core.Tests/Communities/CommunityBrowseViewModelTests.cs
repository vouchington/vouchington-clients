using System.Net;
using System.Text.Json.Nodes;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Communities;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Support;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.Core.Tests.Communities;

public sealed class CommunityBrowseViewModelTests
{
  [Fact]
  public async Task SearchAsyncTrimsQueryAndMapsRows()
  {
    var (viewModel, handler) = CreateViewModel(new RecordingHandler("""
        {
          "active_ban_community_ids": ["community-1"],
          "results": [
            { "id": "community-1" },
            { "id": "missing-community" }
          ],
          "page_info": { "end_cursor": null, "has_next_page": false, "start_cursor": null },
          "communities": {
            "community-1": {
              "id": "community-1",
              "name": "Community One",
              "slug": "community-one",
              "markdown": "About",
              "visibility": "public",
              "member_roster_visibility": "members",
              "list_type": null,
              "member_invites_allowed_at": null,
              "post_approval_required_at": null,
              "allow_review_posts": true,
              "allow_experience_posts": true,
              "created_by_id": "user-1",
              "created_at": "2026-07-01T00:00:00Z",
              "updated_at": "2026-07-01T00:00:00Z"
            }
          },
          "users": {
            "user-1": {
              "id": "user-1",
              "username": "owner",
              "roles": ["user"],
              "name": "Owner"
            }
          },
          "community_metrics": {
            "community-1": {
              "id": "community-1",
              "member_count": 7,
              "post_count": 3
            }
          }
        }
        """));

    viewModel.Query = "  test query  ";

    await viewModel.SearchAsync(TestContext.Current.CancellationToken);

    Assert.Equal(LoadState.Loaded, viewModel.State);
    Assert.Equal("communities", viewModel.DisplayedList?.List.Kind);
    Assert.False(viewModel.HasError);
    Assert.Single(viewModel.Results);
    Assert.Equal("community-1", viewModel.Results[0].Id);
    Assert.Equal(7, viewModel.Results[0].MemberCount);
    Assert.Equal(3, viewModel.Results[0].PostCount);
    Assert.False(viewModel.Results[0].Archived);
    Assert.True(viewModel.Results[0].HasActiveBan);
    Assert.Equal(HttpMethod.Get, handler.Method);
    Assert.Equal("/api/v1/communities?q=test%20query&sort=discovery", handler.PathAndQuery);

    viewModel.ResetForViewerChange();

    var publicRow = Assert.Single(viewModel.Results);
    Assert.Equal("community-1", publicRow.Id);
    Assert.False(publicRow.HasActiveBan);
    Assert.Null(publicRow.StaffProvenance);
    Assert.Equal(LoadState.Idle, viewModel.State);
    Assert.False(viewModel.HasError);
  }

  [Theory]
  [InlineData(CommunityBrowseSort.Members, "members")]
  [InlineData(CommunityBrowseSort.Name, "name")]
  public async Task ChangingSortPreservesTheQueryAndRequestsServerOrder(CommunityBrowseSort sort, string expected)
  {
    var (model, handler) = CreateViewModel(new RecordingHandler(ApiFixtureLoader.LoadResponse("web.communities.search.default")));
    model.Query = "  gardens  ";

    await model.ChangeSortAsync(sort, TestContext.Current.CancellationToken);

    Assert.Equal($"/api/v1/communities?q=gardens&sort={expected}", handler.PathAndQuery);
    Assert.Equal(LoadState.Loaded, model.State);
    Assert.Single(model.Results);
  }

  [Fact]
  public async Task LocaleChangeRefreshesSortLabelsAndPreservesSelectionAndResults()
  {
    using var controller = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    var handler = new RecordingHandler(ApiFixtureLoader.LoadResponse("web.communities.search.default"));
    var service = new ApiCommunitiesService(new VouchaApiClient(new HttpClient(handler)
    {
      BaseAddress = new Uri("https://api.test"),
    }));
    var model = new CommunityBrowseViewModel(service, new UiLocalization(controller), controller);
    await model.ChangeSortAsync(CommunityBrowseSort.Members, TestContext.Current.CancellationToken);
    var previous = Assert.Single(model.Results);
    Assert.Equal("Most Members", model.SortLabels[(int)model.Sort]);
    var changed = new List<string?>();
    model.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

    controller.ApplySavedLocale("es");

    Assert.Contains(nameof(model.SortLabels), changed);
    Assert.Contains(nameof(model.Results), changed);
    Assert.Equal(CommunityBrowseSort.Members, model.Sort);
    Assert.Equal(new[] { "Descubrimiento", "Más miembros", "Nombre A-Z" }, model.SortLabels);
    Assert.Equal(previous.Id, Assert.Single(model.Results).Id);
  }

  [Fact]
  public async Task SearchAsyncCapturesApiFailures()
  {
    var (viewModel, handler) = CreateViewModel(
        new RecordingHandler("""{"error":"nope"}""", HttpStatusCode.BadRequest));
    var changed = new List<string?>();
    viewModel.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

    viewModel.Query = "test";

    await viewModel.SearchAsync(TestContext.Current.CancellationToken);

    Assert.Equal(LoadState.Error, viewModel.State);
    Assert.True(viewModel.HasError);
    Assert.NotNull(viewModel.ErrorMessage);
    Assert.Empty(viewModel.Results);
    Assert.Equal(HttpMethod.Get, handler.Method);
    Assert.Equal("/api/v1/communities?q=test&sort=discovery", handler.PathAndQuery);
    Assert.Contains(nameof(CommunityBrowseViewModel.HasError), changed);
  }

  [Fact]
  public async Task SearchAsyncReturnsIdleWhenCanceled()
  {
    var (viewModel, handler) = CreateViewModel(new RecordingHandler("""{"results":[],"page_info":{"end_cursor":null,"has_next_page":false,"start_cursor":null},"communities":{},"users":{},"community_metrics":{}}"""));
    var cancellationTokenSource = new CancellationTokenSource();
    cancellationTokenSource.Cancel();

    await viewModel.SearchAsync(cancellationTokenSource.Token);

    Assert.Equal(LoadState.Idle, viewModel.State);
    Assert.False(viewModel.HasError);
    Assert.Empty(viewModel.Results);
  }

  [Fact]
  public async Task OlderSearchCannotRestoreWithheldCommunityAvatar()
  {
    var fixture = ApiFixtureLoader.LoadResponse("web.communities.search.default");
    var latest = JsonNode.Parse(fixture)!;
    latest["communities"]!["community-1"]!["profile_image_placement"] = null;
    using var handler = new OverlappingSearchHandler(fixture, latest.ToJsonString());
    using var client = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var model = new CommunityBrowseViewModel(new ApiCommunitiesService(new VouchaApiClient(client)));
    var token = TestContext.Current.CancellationToken;
    var older = model.SearchAsync(token);
    await handler.Started.Task.WaitAsync(token);
    await model.SearchAsync(token);
    Assert.Null(Assert.Single(model.Results).ProfileImagePlacement);

    handler.Resume.SetResult();
    await older;

    Assert.Null(Assert.Single(model.Results).ProfileImagePlacement);
    Assert.Equal(LoadState.Loaded, model.State);
  }

  private sealed class OverlappingSearchHandler(string first, string next) : HttpMessageHandler
  {
    public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource Resume { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      var older = Started.TrySetResult();
      if (older) await Resume.Task.WaitAsync(cancellationToken);
      return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(older ? first : next) };
    }
  }

  private static (CommunityBrowseViewModel ViewModel, RecordingHandler Handler) CreateViewModel(RecordingHandler handler)
  {
    var service = new ApiCommunitiesService(new VouchaApiClient(new HttpClient(handler)
    {
      BaseAddress = new Uri("https://api.test"),
    }));
    return (new CommunityBrowseViewModel(service), handler);
  }
}
