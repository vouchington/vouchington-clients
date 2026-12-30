using Voucha.Client.Core.Api;
using Voucha.Client.Core.Moderation;
using Voucha.Client.Core.Navigation;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.Core.Tests.Moderation;

public sealed class StaffClassifierTests
{
  [Fact]
  public async Task ClassifiersAppendByOpaqueCursorAndDisplayMissingPrompt()
  {
    using var handler = new RecordingHandler([
      new RecordedResponse("""
          {"results":[{"id":"first","slug":"classifier-one","active_prompt_version":null}],
           "page_info":{"has_next_page":true,"end_cursor":"a+b/c="}}
          """),
      new RecordedResponse(ApiFixtureLoader.LoadResponse("engineering.admin.classifiers.list")),
    ]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var service = new ApiModerationService(new VouchaApiClient(http));
    using var staff = new ModerationAppealsViewModel(service, new NavigationViewer(true, ["moderator"]), classifierService: service);
    var list = Assert.IsType<ModerationViewModel>(staff.Classifiers);
    await list.LoadAsync(TestContext.Current.CancellationToken);
    Assert.True(list.HasMore);
    await list.LoadMoreAsync(TestContext.Current.CancellationToken);
    Assert.False(list.HasMore);
    Assert.Equal(["classifier-one", "post-topic"], list.Items.Select(i => i.Title));
    Assert.Equal(["No active prompt for this classifier.", "fixture-model"], list.Items.Select(i => i.Detail));
    Assert.Equal("/api/v1/admin/classifiers?limit=25", handler.Requests[0].PathAndQuery);
    Assert.Contains("after=a%2Bb%2Fc%3D", handler.Requests[1].PathAndQuery, StringComparison.OrdinalIgnoreCase);
  }

  [Fact]
  public async Task ClassifierFixturePreservesTheActivePromptAndItsThresholds()
  {
    using var handler = new RecordingHandler(ApiFixtureLoader.LoadResponse("engineering.admin.classifiers.list"));
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var service = new ApiModerationService(new VouchaApiClient(http));
    var response = await service.FetchClassifiersAsync(null, TestContext.Current.CancellationToken);
    var classifier = Assert.Single(response.Results);
    Assert.Equal("choice", classifier.Primitive);
    Assert.Equal("topic", classifier.CandidateKind);
    var activation = new DateTimeOffset(2026, 9, 20, 12, 0, 0, TimeSpan.Zero);
    Assert.Equal(activation, classifier.ActivatedAt);
    Assert.Null(classifier.DeactivatedAt);
    var prompt = Assert.IsType<ClassifierPrompt>(classifier.ActivePromptVersion);
    Assert.Equal("00000000-0000-7000-8000-000000000902", prompt.Id);
    Assert.Equal("openai", prompt.ModelProvider);
    Assert.Equal("fixture-model", prompt.ModelName);
    Assert.Equal(0.3, prompt.DefaultLowerThreshold);
    Assert.Equal(0.8, prompt.DefaultUpperThreshold);
    Assert.Equal(activation, prompt.ActivatedAt);
  }

  [Fact]
  public async Task ClosingStaffAppealsDiscardsAnOutstandingClassifierPageAndPreventsFurtherReads()
  {
    using var handler = new RecordingHandler(ApiFixtureLoader.LoadResponse("engineering.admin.classifiers.list"));
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var service = new ApiModerationService(new VouchaApiClient(http));
    var held = new HeldClassifiers();
    using var staff = new ModerationAppealsViewModel(service, new NavigationViewer(true, ["moderator"]), classifierService: held);
    var list = Assert.IsType<ModerationViewModel>(staff.Classifiers);
    var token = TestContext.Current.CancellationToken;
    var pending = list.LoadAsync(token);
    Assert.Equal(1, held.Reads);
    staff.Dispose();
    held.Response.SetResult(await service.FetchClassifiersAsync(null, token));
    await pending;
    Assert.Empty(list.Items);
    await list.LoadAsync(token);
    Assert.Equal(1, held.Reads);
    Assert.Empty(list.Items);
  }

  private sealed class HeldClassifiers : ReviewQueueModerationServiceStub
  {
    public int Reads { get; private set; }
    public TaskCompletionSource<ListResponse<StaffClassifier>> Response { get; } =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    public override Task<ListResponse<StaffClassifier>> FetchClassifiersAsync(string? after, CancellationToken cancellationToken)
    {
      Reads++;
      return Response.Task;
    }
  }

  [Fact]
  public async Task EmptyClassifierStateRequiresACompletedPageAndClearsOnDismissal()
  {
    using var handler = new RecordingHandler("""{"results":[],"page_info":{"has_next_page":false}}""");
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var service = new ApiModerationService(new VouchaApiClient(http));
    using var staff = new ModerationAppealsViewModel(service, new NavigationViewer(true, ["moderator"]), classifierService: service);
    var list = Assert.IsType<ModerationViewModel>(staff.Classifiers);
    Assert.False(list.ShowEmptyClassifiers);
    await list.LoadAsync(TestContext.Current.CancellationToken);
    Assert.True(list.ShowEmptyClassifiers);
    staff.Dispose();
    Assert.False(list.ShowEmptyClassifiers);
  }

  [Theory]
  [InlineData(false, "administrator")]
  [InlineData(true, "developer")]
  public void ClassifiersAreNotAvailableWithoutStaffAccess(bool signedIn, string role)
  {
    using var handler = new RecordingHandler("{}");
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var service = new ApiModerationService(new VouchaApiClient(http));
    using var model = new ModerationAppealsViewModel(service, new NavigationViewer(signedIn, [role]), classifierService: service);
    Assert.Null(model.Classifiers);
    Assert.Empty(handler.Requests);
  }
}
