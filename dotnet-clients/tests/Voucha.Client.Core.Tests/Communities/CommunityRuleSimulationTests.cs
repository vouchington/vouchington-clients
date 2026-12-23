using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Communities;
using Xunit;
using static Voucha.Client.Core.Tests.Communities.CommunityDetailViewModelCoverageFixtures;

namespace Voucha.Client.Core.Tests.Communities;

public sealed class CommunityRuleSimulationTests
{
  private static CancellationToken Token => TestContext.Current.CancellationToken;
  private static string SavedText => CommunityAgentPromptPagingTests.Fixture().CommunityAgentPrompts[0].Prompt;

  [Theory]
  [InlineData(null, null)]
  [InlineData(" \n ", null)]
  [InlineData("saved", null)]
  [InlineData("  Flag referral spam \r\n", "Flag referral spam")]
  public async Task TheRequestCarriesTheTextOnlyWhenItChanged(string? typed, string? sent)
  {
    var (service, model, _) = await LoadAsync();
    using var owned = model;
    service.SimulationHandler = _ => Task.FromResult(Simulation());

    Assert.True(await model.SimulateRuleAsync(typed == "saved" ? $" {SavedText}\n" : typed, 24, 10, Token));

    Assert.Equal([new CommunityAutomodSimulationRequest("prompt-1", sent, 24, 10)], service.SimulationRequests);
  }

  [Theory]
  [InlineData("hold", true, "Rule action: Hold")]
  [InlineData("quarantine", false, "Rule action: quarantine")]
  public async Task TheSummaryNamesTheActionAndShowsTheEstimateOnlyWhenSent(string action, bool estimated, string line)
  {
    var (service, model, _) = await LoadAsync();
    using var owned = model;
    service.SimulationHandler = _ => Task.FromResult(Simulation(
        action, estimated ? new CommunityAutomodFalsePositiveEstimate(8, 2, 0.25m) : null));

    await model.SimulateRuleAsync(null, 168, null, Token);

    List<string> expected = ["Simulation sample. Posts: 3. Flagged: 1.", line];
    if (estimated) expected.Add("Estimate sample. Flagged: 8. Approved: 2.");
    Assert.Equal(expected, model.RuleSimulationSummary);
    Assert.Equal("flagged", Assert.Single(model.RuleSimulationFlaggedPosts).PostId);
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task AFailedRunShowsTheErrorAndNoEarlierResult(bool timedOut)
  {
    var (service, model, _) = await LoadAsync();
    using var owned = model;
    service.SimulationHandler = _ => Task.FromResult(Simulation());
    await model.SimulateRuleAsync(null, 168, null, Token);
    Exception failure = timedOut ? new TaskCanceledException("Timed out") : new HttpRequestException("offline");
    service.SimulationHandler = _ => Task.FromException<CommunityAutomodSimulation>(failure);

    Assert.False(await model.SimulateRuleAsync(null, 168, null, Token));

    Assert.Null(model.RuleSimulation);
    Assert.Empty(model.RuleSimulationSummary);
    Assert.Empty(model.RuleSimulationFlaggedPosts);
    Assert.Equal(failure.Message, model.ErrorMessage);
    Assert.True(model.HasError);
    Assert.False(model.IsSimulatingRule);
  }

  [Theory]
  [InlineData("rule", true)]
  [InlineData("rule", false)]
  [InlineData("account", true)]
  [InlineData("account", false)]
  [InlineData("community", true)]
  [InlineData("community", false)]
  public async Task ALateAnswerIsDroppedAfterTheRuleAccountOrCommunityChanged(string change, bool succeeds)
  {
    var (service, model, session) = await LoadAsync();
    using var owned = model;
    var answer = new TaskCompletionSource<CommunityAutomodSimulation>();
    service.SimulationHandler = _ => answer.Task;
    var run = model.SimulateRuleAsync(null, 168, null, Token);

    if (change == "rule") model.ChooseSimulationRule("prompt-2");
    else if (change == "account") session.Change("other");
    else await model.LoadSurfaceAsync("community-2", CommunityDetailSurfaceSection.AgentPrompts, Token);
    if (succeeds) answer.SetResult(Simulation());
    else answer.SetException(new HttpRequestException("offline"));

    Assert.False(await run);
    Assert.Null(model.RuleSimulation);
    Assert.Null(model.ErrorMessage);
    Assert.False(model.IsSimulatingRule);
  }

  [Theory]
  [InlineData("rule")]
  [InlineData("account")]
  public async Task AShownResultIsDroppedWhenItsRuleOrAccountChanges(string change)
  {
    var (service, model, session) = await LoadAsync();
    using var owned = model;
    service.SimulationHandler = _ => Task.FromResult(Simulation());
    await model.SimulateRuleAsync(null, 168, null, Token);
    model.ChooseSimulationRule("prompt-1");
    Assert.NotNull(model.RuleSimulation);

    if (change == "rule") model.ChooseSimulationRule("prompt-2");
    else session.Change("other");

    Assert.Null(model.RuleSimulation);
  }

  [Theory]
  [InlineData(false, false)]
  [InlineData(false, true)]
  [InlineData(true, false)]
  [InlineData(true, true)]
  public async Task SavingOrDeletingTheRuleDropsItsResult(bool deletes, bool leaves)
  {
    var (service, model, _) = await LoadAsync();
    using var owned = model;
    service.SimulationHandler = _ => Task.FromResult(Simulation());
    var committed = new TaskCompletionSource();
    service.AgentPromptMutationHandler = _ => committed.Task;
    await model.SimulateRuleAsync(null, 168, null, Token);

    var write = deletes
        ? model.DeleteAgentPromptAsync("prompt-1", Token)
        : model.UpdateAgentPromptAsync("prompt-1", automodAction: "unpublish", cancellationToken: Token);
    if (leaves) await model.SelectSectionAsync(CommunityDetailSurfaceSection.Posts, Token);
    committed.SetResult();
    await write;

    Assert.Null(model.RuleSimulation);
  }

  [Fact]
  public async Task OnlyOneRunGoesAtATimeUntilTheAccountChanges()
  {
    var (service, model, session) = await LoadAsync();
    using var owned = model;
    var first = new TaskCompletionSource<CommunityAutomodSimulation>();
    service.SimulationHandler = _ => first.Task;
    var run = model.SimulateRuleAsync(null, 168, null, Token);
    model.ChooseSimulationRule("prompt-2");

    Assert.False(await model.SimulateRuleAsync(null, 168, null, Token));
    Assert.Single(service.SimulationRequests);

    session.Change("other");
    var second = new TaskCompletionSource<CommunityAutomodSimulation>();
    service.SimulationHandler = _ => second.Task;
    var next = model.SimulateRuleAsync(null, 168, null, Token);
    first.SetResult(Simulation());
    await run;
    Assert.True(model.IsSimulatingRule);
    second.SetResult(Simulation());
    Assert.True(await next);
    Assert.False(model.IsSimulatingRule);
  }

  [Theory]
  [InlineData(10_000, 168, 1, true)]
  [InlineData(1, 24, 50, true)]
  [InlineData(1, 720, null, true)]
  [InlineData(10_001, 168, 25, false)]
  [InlineData(1, 12, 25, false)]
  [InlineData(1, 168, 0, false)]
  [InlineData(1, 168, 51, false)]
  public async Task OnlyOptionsTheServerAcceptsAreSent(int length, int hours, int? limit, bool sent)
  {
    var (service, model, _) = await LoadAsync();
    using var owned = model;
    service.SimulationHandler = _ => Task.FromResult(Simulation());

    Assert.Equal(sent, await model.SimulateRuleAsync(new string('a', length), hours, limit, Token));

    Assert.Equal(sent ? 1 : 0, service.SimulationRequests.Count);
  }

  [Fact]
  public async Task NothingRunsUntilARuleIsChosen()
  {
    var (service, model, _) = await LoadAsync();
    using var owned = model;
    model.ChooseSimulationRule(" ");

    Assert.False(await model.SimulateRuleAsync(null, 168, null, Token));
    Assert.Empty(service.SimulationRequests);
  }

  private static async Task<(ScriptedCommunitiesService, CommunityDetailViewModel, Session)> LoadAsync()
  {
    var service = new ScriptedCommunitiesService();
    var detail = CreateDetailResponse(true, false, membershipRole: "moderator");
    SeedLoadResponseSet(service, detail, detail);
    service.AgentPromptPageHandler = _ => Task.FromResult(CommunityAgentPromptPagingTests.Fixture());
    var session = new Session();
    var model = new CommunityDetailViewModel(service, session);
    await model.LoadSurfaceAsync("community-1", CommunityDetailSurfaceSection.AgentPrompts, Token);
    model.ChooseSimulationRule("prompt-1");
    return (service, model, session);
  }

  private static CommunityAutomodSimulation Simulation(
      string action = "record_only", CommunityAutomodFalsePositiveEstimate? estimate = null) =>
      new(new CommunityAutomodSimulationSummary("prompt-1", 168, 3, 1, action, estimate),
      [
        new CommunityAutomodSimulationResult("flagged", "Title", "text", default, "Excerpt", true),
        new CommunityAutomodSimulationResult("passed", "Other", "text", default, "Other", false),
      ]);

  private sealed class Session : ISessionStore
  {
    public event EventHandler<SessionChangedEventArgs>? SessionChanged;
    public SessionSnapshot Current { get; private set; } = Snapshot("moderator-1");
    public void Change(string id)
    {
      Current = Snapshot(id);
      SessionChanged?.Invoke(this, new SessionChangedEventArgs(Current));
    }
    public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task SignOutAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    private static SessionSnapshot Snapshot(string id) => new(new User(id, id, Roles: ["moderator"]));
  }
}
