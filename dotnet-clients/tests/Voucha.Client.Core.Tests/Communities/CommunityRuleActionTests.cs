using System.Text.Json;
using System.Text.Json.Nodes;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Communities;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Tests.Api;
using Xunit;
using static Voucha.Client.Core.Tests.Communities.CommunityDetailViewModelCoverageFixtures;

namespace Voucha.Client.Core.Tests.Communities;

public sealed class CommunityRuleActionTests
{
  private static CancellationToken Token => TestContext.Current.CancellationToken;

  [Fact]
  public void CommunityWithoutAutomodActionDecodes()
  {
    var body = ApiFixtureLoader.LoadResponse("web.communities.show.default");

    var response = JsonSerializer.Deserialize<CommunityResponse>(body, VouchaApiJson.Options)!;

    Assert.DoesNotContain("automod_action", body, StringComparison.Ordinal);
    Assert.NotEmpty(response.Community.Id);
  }

  [Theory]
  [InlineData("Rewritten rule")]
  [InlineData("")]
  public async Task RuleWithoutTextPermissionSendsOnlyTheChosenAction(string typed)
  {
    var (_, model, requests) = await LoadRulesAsync("record_only", canEditText: false);
    using var owned = model;

    Assert.True(await model.UpdateAgentPromptAsync("prompt-1", typed, "unpublish", Token));

    Assert.Equal("{\"automod_action\":\"unpublish\"}", Assert.Single(requests));
  }

  [Fact]
  public async Task RuleWithoutTextPermissionAndNoActionChangeSendsNothing()
  {
    var (_, model, requests) = await LoadRulesAsync("record_only", canEditText: false);
    using var owned = model;

    Assert.False(await model.UpdateAgentPromptAsync("prompt-1", "Rewritten rule", "record_only", Token));

    Assert.Empty(requests);
  }

  [Fact]
  public async Task SavedActionIsNotPendingOrResentAfterItsRefreshFails()
  {
    var (service, model, requests) = await LoadRulesAsync("record_only", canEditText: true);
    using var owned = model;
    var changedElsewhere = model.AgentPrompts[0] with { AutomodAction = "hold" };
    var pick = new CommunityRuleActionPick();
    void ShowRule() => pick.Load("prompt-1", model.AgentPrompts.FirstOrDefault(rule => rule.Id == "prompt-1")?.AutomodAction);
    model.PropertyChanged += (_, args) =>
    {
      if (args.PropertyName == nameof(CommunityDetailViewModel.AgentPrompts)) ShowRule();
    };
    ShowRule();
    pick.Pick("unpublish");
    service.AgentPromptPageHandler = _ => Task.FromException<CommunityAgentPromptsResponse>(
        new HttpRequestException("offline"));

    Assert.False(await model.UpdateAgentPromptAsync("prompt-1", null, pick.Picked, Token));

    Assert.True(model.HasError);
    Assert.Equal("unpublish", pick.Shown);
    Assert.Null(pick.Picked);

    service.AgentPromptPageHandler = _ => Task.FromResult(
        CommunityAgentPromptPagingTests.Fixture() with { CommunityAgentPrompts = [changedElsewhere] });
    await model.LoadAgentPromptsAsync(Token);
    Assert.Equal("hold", pick.Shown);
    Assert.True(await model.UpdateAgentPromptAsync("prompt-1", "Rewritten rule", pick.Picked, Token));

    Assert.Equal(["{\"automod_action\":\"unpublish\"}", "{\"prompt\":\"Rewritten rule\"}"], requests);
  }

  [Fact]
  public async Task ChangingOnlyTheActionSendsNoRuleText()
  {
    var (_, model, requests) = await LoadRulesAsync("record_only", canEditText: true);
    using var owned = model;
    var text = new CommunityRuleTextEdit();
    text.Load("prompt-1", model.AgentPrompts[0].Prompt);

    Assert.True(await model.SaveAgentPromptAsync("prompt-1", text, "unpublish", Token));

    Assert.Equal("{\"automod_action\":\"unpublish\"}", Assert.Single(requests));
  }

  [Fact]
  public async Task SavedTextStaysShownAndIsNotResentAfterItsRefreshFails()
  {
    var (service, model, requests) = await LoadRulesAsync("record_only", canEditText: true);
    using var owned = model;
    var text = new CommunityRuleTextEdit();
    void ShowRule() => text.Load("prompt-1", model.AgentPrompts.FirstOrDefault(rule => rule.Id == "prompt-1")?.Prompt);
    model.PropertyChanged += (_, args) =>
    {
      if (args.PropertyName == nameof(CommunityDetailViewModel.AgentPrompts)) ShowRule();
    };
    ShowRule();
    text.Type(" Rewritten rule ");
    service.AgentPromptPageHandler = _ => Task.FromException<CommunityAgentPromptsResponse>(
        new HttpRequestException("offline"));

    Assert.False(await model.SaveAgentPromptAsync("prompt-1", text, null, Token));

    Assert.Equal("Rewritten rule", text.Shown);
    Assert.Null(text.Edited);
    Assert.Equal("{\"prompt\":\"Rewritten rule\"}", Assert.Single(requests));
  }

  [Fact]
  public async Task TextRestoredDuringASaveSurvivesARejectedSecondUpdate()
  {
    var (service, model, _) = await LoadRulesAsync("record_only", canEditText: true);
    using var owned = model;
    var original = model.AgentPrompts[0].Prompt;
    var text = new CommunityRuleTextEdit();
    void ShowRule() => text.Load("prompt-1", model.AgentPrompts.FirstOrDefault(rule => rule.Id == "prompt-1")?.Prompt);
    model.PropertyChanged += (_, args) =>
    {
      if (args.PropertyName == nameof(CommunityDetailViewModel.AgentPrompts)) ShowRule();
    };
    ShowRule();
    var saved = new TaskCompletionSource<CommunityAgentPrompt>();
    service.AgentPromptUpdateHandler = _ => saved.Task;
    service.AgentPromptPageHandler = _ => Task.FromException<CommunityAgentPromptsResponse>(
        new HttpRequestException("offline"));
    text.Type("Rewritten rule");
    var first = model.SaveAgentPromptAsync("prompt-1", text, null, Token);
    text.Type(original);

    Assert.False(await model.SaveAgentPromptAsync("prompt-1", text, null, Token));
    saved.SetResult(CommunityAgentPromptPagingTests.Fixture().CommunityAgentPrompts[0]);
    await first;

    Assert.Equal(original, text.Edited);
  }

  [Fact]
  public async Task TextFromAFailedSaveIsNotSentBackAfterSomeoneElseSavesIt()
  {
    var (service, model, _) = await LoadRulesAsync("record_only", canEditText: true);
    using var owned = model;
    var original = model.AgentPrompts[0].Prompt;
    var text = new CommunityRuleTextEdit();
    void ShowRule() => text.Load("prompt-1", model.AgentPrompts.FirstOrDefault(rule => rule.Id == "prompt-1")?.Prompt);
    model.PropertyChanged += (_, args) =>
    {
      if (args.PropertyName == nameof(CommunityDetailViewModel.AgentPrompts)) ShowRule();
    };
    ShowRule();
    var changedElsewhere = model.AgentPrompts[0] with { Prompt = "Rewritten rule" };
    service.AgentPromptUpdateHandler = _ => Task.FromException<CommunityAgentPrompt>(
        new HttpRequestException("offline"));
    text.Type("Rewritten rule");
    Assert.False(await model.SaveAgentPromptAsync("prompt-1", text, null, Token));
    text.Type(original);

    service.AgentPromptPageHandler = _ => Task.FromResult(
        CommunityAgentPromptPagingTests.Fixture() with { CommunityAgentPrompts = [changedElsewhere] });
    await model.LoadAgentPromptsAsync(Token);

    Assert.Null(text.Edited);
  }

  [Fact]
  public async Task RestoringTheShownTextOfAnUntidyRuleSendsOnlyTheAction()
  {
    var (service, model, requests) = await LoadRulesAsync("record_only", canEditText: true);
    using var owned = model;
    var untidy = model.AgentPrompts[0] with { Prompt = "  First\r\nSecond  " };
    service.AgentPromptPageHandler = _ => Task.FromResult(
        CommunityAgentPromptPagingTests.Fixture() with { CommunityAgentPrompts = [untidy] });
    await model.LoadAgentPromptsAsync(Token);
    var text = new CommunityRuleTextEdit();
    text.Load("prompt-1", model.AgentPrompts[0].Prompt);
    var shown = text.Shown;
    text.Type("Something else");
    text.Type(shown);

    Assert.True(await model.SaveAgentPromptAsync("prompt-1", text, "unpublish", Token));

    Assert.Equal("{\"automod_action\":\"unpublish\"}", Assert.Single(requests));
  }

  [Fact]
  public async Task AWriteAbandonedByAReloadLeavesTheNextWritesTextMarked()
  {
    var (service, model, _) = await LoadRulesAsync("record_only", canEditText: true);
    using var owned = model;
    var rule = model.AgentPrompts[0];
    var text = new CommunityRuleTextEdit();
    text.Load("prompt-1", rule.Prompt);
    var abandoned = new TaskCompletionSource<CommunityAgentPrompt>();
    var pending = new TaskCompletionSource<CommunityAgentPrompt>();
    service.AgentPromptUpdateHandler = _ => abandoned.Task;
    text.Type("First");
    var first = model.SaveAgentPromptAsync("prompt-1", text, null, Token);
    await model.LoadSurfaceAsync("community-1", CommunityDetailSurfaceSection.AgentPrompts, Token);
    service.AgentPromptUpdateHandler = _ => pending.Task;
    text.Type("Second");
    var second = model.SaveAgentPromptAsync("prompt-1", text, null, Token);

    abandoned.SetResult(rule);
    Assert.False(await first);
    text.Type(rule.Prompt);
    text.Load("prompt-1", "Second");

    Assert.Equal(rule.Prompt, text.Edited);
    pending.SetResult(rule);
    await second;
  }

  [Fact]
  public async Task SaveFinishingAfterASectionSwitchLeavesTheOtherSectionsRows()
  {
    var (service, model, _) = await LoadRulesAsync("record_only", canEditText: true);
    using var owned = model;
    var saved = new TaskCompletionSource<CommunityAgentPrompt>();
    service.AgentPromptUpdateHandler = _ => saved.Task;
    var update = model.UpdateAgentPromptAsync("prompt-1", null, "unpublish", Token);
    await model.SelectSectionAsync(CommunityDetailSurfaceSection.Bans, Token);
    var rows = model.Moderation;

    saved.SetResult(CommunityAgentPromptPagingTests.Fixture().CommunityAgentPrompts[0]);

    Assert.False(await update);
    Assert.Same(rows, model.Moderation);
  }

  [Fact]
  public async Task UnknownRuleActionShowsItsRawValueAndIsNeverSentBack()
  {
    var (_, model, requests) = await LoadRulesAsync("quarantine", canEditText: true);
    using var owned = model;

    var row = Assert.Single(model.Moderation);
    Assert.Equal(UiText.ProtocolValue("quarantine"), row.RuleActionText);
    Assert.True(await model.UpdateAgentPromptAsync("prompt-1", "Rewritten rule", "quarantine", Token));
    Assert.True(await model.UpdateAgentPromptAsync("prompt-1", null, "record_only", Token));

    Assert.Equal(["{\"prompt\":\"Rewritten rule\"}", "{\"automod_action\":\"record_only\"}"], requests);
  }

  [Theory]
  [InlineData(null, "{\"prompt\":\"Rewritten rule\"}")]
  [InlineData("hold", "{\"prompt\":\"Rewritten rule\",\"automod_action\":\"hold\"}")]
  public async Task UpdateAfterAReloadSendsAnActionOnlyWhenItWasPicked(string? picked, string expected)
  {
    var (service, model, requests) = await LoadRulesAsync("record_only", canEditText: true);
    using var owned = model;
    var pick = new CommunityRuleActionPick();
    pick.Load("prompt-1", model.AgentPrompts[0].AutomodAction);
    if (picked is not null) pick.Pick(picked);
    var changedElsewhere = model.AgentPrompts[0] with { AutomodAction = "unpublish" };
    service.AgentPromptPageHandler = _ => Task.FromResult(
        CommunityAgentPromptPagingTests.Fixture() with { CommunityAgentPrompts = [changedElsewhere] });
    await model.LoadAgentPromptsAsync(Token);
    pick.Load("prompt-1", model.AgentPrompts[0].AutomodAction);

    Assert.True(await model.UpdateAgentPromptAsync("prompt-1", "Rewritten rule", pick.Picked, Token));

    Assert.Equal(expected, Assert.Single(requests));
  }

  [Theory]
  [InlineData(null)]
  [InlineData("unpublish")]
  [InlineData("quarantine")]
  public async Task RecentActionShowsItsRuleActionWhenPresent(string? action)
  {
    var body = JsonNode.Parse(ApiFixtureLoader.LoadResponse("web.communities.automod-recent-actions.default"))!;
    body["automod_actions"]![0]!["automod_action"] = action;
    var service = new ScriptedCommunitiesService();
    SeedLoadResponseSet(service, CreateDetailResponse(true, false, membershipRole: "moderator"));
    service.AutomodRecentActionsResponses.Enqueue(body.Deserialize<CommunityAutomodActionsResponse>(VouchaApiJson.Options)!);
    using var model = new CommunityDetailViewModel(service);
    await model.LoadSurfaceAsync("community-1", CommunityDetailSurfaceSection.Posts, Token);

    await model.LoadAutomodRecentActionsAsync(cancellationToken: Token);

    var expected = action switch
    {
      null => (UiText?)null,
      "unpublish" => UiText.Localized(UiMessageKey.ExtractedCommunitiesCommunityAutomodActionFormUnpublish2db04a54),
      _ => UiText.ProtocolValue(action),
    };
    var actual = Assert.Single(model.Moderation).RuleActionText;
    Assert.Equal(expected?.Key, actual?.Key);
    Assert.Equal(expected?.VerbatimValue, actual?.VerbatimValue);
  }

  [Theory]
  [InlineData("record_only", "approve")]
  [InlineData("approve", "hold")]
  public async Task RuleChangesToAndFromApprove(string from, string to)
  {
    var (_, model, requests) = await LoadRulesAsync(from, canEditText: false);
    using var owned = model;

    Assert.True(await model.UpdateAgentPromptAsync("prompt-1", null, to, Token));

    Assert.Equal($"{{\"automod_action\":\"{to}\"}}", Assert.Single(requests));
  }

  [Fact]
  public void ApproveIsOfferedSecondAndNamedAndDescribed()
  {
    Assert.Equal(["record_only", "approve", "hold", "unpublish"], CommunityRuleActions.Selectable);
    Assert.Equal("Approve", UiLocalization.English.Resolve(CommunityRuleActions.Label("approve")!.Value));
    Assert.Equal("Approve a post that is waiting for approval. It has no effect on a published post. " +
        "Write the rule as a description of the posts to approve.",
        UiLocalization.English.Localize(CommunityRuleActions.DescriptionKey("approve")!.Value));
  }

  private static async Task<(ScriptedCommunitiesService, CommunityDetailViewModel, List<string>)> LoadRulesAsync(
      string action, bool canEditText)
  {
    var service = new ScriptedCommunitiesService();
    SeedLoadResponseSet(service, CreateDetailResponse(true, false, membershipRole: "moderator"));
    var page = CommunityAgentPromptPagingTests.Fixture();
    var rule = page.CommunityAgentPrompts[0] with { AutomodAction = action, CanEditText = canEditText };
    service.AgentPromptPageHandler = _ => Task.FromResult(page with { CommunityAgentPrompts = [rule] });
    var requests = new List<string>();
    service.AgentPromptUpdateHandler = request =>
    {
      requests.Add(JsonSerializer.Serialize(request, VouchaApiJson.Options));
      return Task.FromResult(rule);
    };
    var model = new CommunityDetailViewModel(service);
    await model.LoadSurfaceAsync("community-1", CommunityDetailSurfaceSection.AgentPrompts, Token);
    return (service, model, requests);
  }
}
