using Voucha.Client.Core.Api;
using Voucha.Client.Core.Communities;
using Xunit;
using static Voucha.Client.Core.Tests.Communities.CommunityDetailViewModelCoverageFixtures;

namespace Voucha.Client.Core.Tests.Communities;

/// <summary>What the rule's text field shows around a save that is running or has just finished.</summary>
public sealed class CommunityRuleSaveTests
{
  private static CancellationToken Token => TestContext.Current.CancellationToken;

  [Theory]
  [InlineData(" \n ", "unpublish")]
  [InlineData("", null)]
  public async Task AClearedBoxSendsNothingAndAsksForTheText(string typed, string? action)
  {
    var rules = await Rules.LoadAsync();
    using var owned = rules.Model;
    var requests = rules.Record();
    rules.Text.Type(typed);

    Assert.False(await rules.Model.SaveAgentPromptAsync("prompt-1", rules.Text, action, Token));

    Assert.Empty(requests);
    Assert.True(rules.Text.IsRequired);
    Assert.Equal(typed, rules.Text.Shown);
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task ABoxThatWasNotClearedStillSavesOnlyTheAction(bool canEditText)
  {
    var rules = await Rules.LoadAsync(canEditText);
    using var owned = rules.Model;
    var requests = rules.Record();
    if (!canEditText) rules.Text.Type(string.Empty);

    await rules.Model.SaveAgentPromptAsync("prompt-1", rules.Text, "unpublish", Token);

    Assert.Equal([new CommunityAgentPromptUpdateRequest(null, "unpublish")], requests);
    Assert.False(rules.Text.IsRequired);
  }

  [Theory]
  [InlineData("update succeeds", false)]
  [InlineData("update fails", false)]
  [InlineData("delete fails", true)]
  public async Task ARefusedUpdateLeavesNoEarlierUpdatesMessage(string earlier, bool errorStays)
  {
    var rules = await Rules.LoadAsync();
    using var owned = rules.Model;
    var requests = rules.Record();
    var offline = new HttpRequestException("offline");
    if (earlier == "update fails")
      rules.Service.AgentPromptUpdateHandler = _ => Task.FromException<CommunityAgentPrompt>(offline);
    rules.Service.AgentPromptMutationHandler = _ => Task.FromException(offline);
    if (earlier == "delete fails") await rules.Model.DeleteAgentPromptAsync("prompt-1", Token);
    else await rules.Model.SaveAgentPromptAsync("prompt-1", rules.Text, "unpublish", Token);
    Assert.Equal(earlier != "update succeeds", rules.Model.HasError);
    requests.Clear();
    rules.Text.Type(string.Empty);

    await rules.Model.SaveAgentPromptAsync("prompt-1", rules.Text, null, Token);

    Assert.Empty(requests);
    Assert.Equal(errorStays, rules.Model.HasError);
    Assert.Equal(errorStays ? "offline" : null, rules.Model.ErrorMessage);
  }

  [Fact]
  public async Task ABlankTextGivenDirectlyIsRefusedWithItsAction()
  {
    var rules = await Rules.LoadAsync();
    using var owned = rules.Model;
    var requests = rules.Record();

    Assert.False(await rules.Model.UpdateAgentPromptAsync("prompt-1", " ", "unpublish", Token));

    Assert.Empty(requests);
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task TextRestoredDuringASaveOutlastsSomeoneElsesChange(bool succeeds)
  {
    var rules = await Rules.LoadAsync();
    using var owned = rules.Model;
    rules.Text.Type("Rewritten rule");
    var (save, finish) = rules.StartSave();
    rules.Text.Type(rules.First.Prompt);
    await rules.ServeAsync("Changed elsewhere");

    finish(succeeds);
    await save;

    Assert.Equal(rules.First.Prompt, rules.Text.Edited);
  }

  [Fact]
  public async Task ARunningSaveIsStillTrackedAfterChoosingAnotherRuleAndBack()
  {
    var rules = await Rules.LoadAsync();
    using var owned = rules.Model;
    rules.Text.Type("Rewritten rule");
    var (save, finish) = rules.StartSave();
    rules.Choose("prompt-2");
    rules.Choose("prompt-1");
    rules.Text.Type("Half typed");
    rules.Text.Type(rules.First.Prompt);
    await rules.ServeAsync("Rewritten rule");

    finish(true);
    await save;

    Assert.Equal(rules.First.Prompt, rules.Text.Edited);
  }

  [Fact]
  public async Task ASaveFinishingAfterTheRulesWereReopenedKeepsTheNewerRows()
  {
    var rules = await Rules.LoadAsync();
    using var owned = rules.Model;
    rules.Text.Type("Rewritten rule");
    var (save, finish) = rules.StartSave();
    rules.Serve("Changed elsewhere");
    await rules.Model.LoadSurfaceAsync("community-1", CommunityDetailSurfaceSection.AgentPrompts, Token);

    finish(true);
    await save;

    Assert.Equal("Changed elsewhere", rules.Model.AgentPrompts[0].Prompt);
    Assert.Equal("Changed elsewhere", rules.Text.Shown);
  }

  private sealed class Rules
  {
    private string chosen = "prompt-1";
    public required ScriptedCommunitiesService Service { get; init; }
    public required CommunityDetailViewModel Model { get; init; }
    public required CommunityAgentPrompt First { get; init; }
    public CommunityRuleTextEdit Text { get; } = new();

    public static async Task<Rules> LoadAsync(bool canEditText = true)
    {
      var service = new ScriptedCommunitiesService();
      SeedLoadResponseSet(service, CreateDetailResponse(true, false, membershipRole: "moderator"));
      var first = CommunityAgentPromptPagingTests.Fixture().CommunityAgentPrompts[0] with { CanEditText = canEditText };
      var rules = new Rules { Service = service, Model = new CommunityDetailViewModel(service), First = first };
      rules.Model.PropertyChanged += (_, args) =>
      {
        if (args.PropertyName == nameof(CommunityDetailViewModel.AgentPrompts)) rules.Choose(rules.chosen);
      };
      rules.Serve(first.Prompt);
      await rules.Model.LoadSurfaceAsync("community-1", CommunityDetailSurfaceSection.AgentPrompts, Token);
      return rules;
    }

    /// <summary>Follows a rule the way the page's text field does.</summary>
    public void Choose(string id)
    {
      chosen = id;
      var shown = Model.AgentPrompts.FirstOrDefault(rule => rule.Id == id);
      Text.Load(id, shown is { CanEditText: true } ? shown.Prompt : null);
    }

    public List<CommunityAgentPromptUpdateRequest> Record()
    {
      var requests = new List<CommunityAgentPromptUpdateRequest>();
      Service.AgentPromptUpdateHandler = request =>
      {
        requests.Add(request);
        return Task.FromResult(First);
      };
      return requests;
    }

    /// <summary>Serves <c>prompt-1</c> with this text, and a second rule.</summary>
    public void Serve(string prompt) => Service.AgentPromptPageHandler = _ => Task.FromResult(
        CommunityAgentPromptPagingTests.Fixture() with
        {
          CommunityAgentPrompts = [First with { Prompt = prompt }, First with { Id = "prompt-2" }],
        });

    public async Task ServeAsync(string prompt)
    {
      Serve(prompt);
      await Model.LoadAgentPromptsAsync(Token);
    }

    public (Task Save, Action<bool> Finish) StartSave()
    {
      var answer = new TaskCompletionSource<CommunityAgentPrompt>();
      Service.AgentPromptUpdateHandler = _ => answer.Task;
      var save = Model.SaveAgentPromptAsync("prompt-1", Text, null, Token);
      void Finish(bool succeeds)
      {
        if (succeeds) answer.SetResult(First);
        else answer.SetException(new HttpRequestException("offline"));
      }
      return (save, Finish);
    }
  }
}
