using Voucha.Client.Core.Api;
using Voucha.Client.Core.Communities;
using Xunit;
using static Voucha.Client.Core.Tests.Communities.CommunityDetailViewModelCoverageFixtures;

namespace Voucha.Client.Core.Tests.Communities;

/// <summary>What the rule's text field shows around a save that is running or has just finished.</summary>
public sealed class CommunityRuleSaveTests
{
  private static CancellationToken Token => TestContext.Current.CancellationToken;

  [Fact]
  public async Task SavingAnActionWithABlankTextBoxShowsTheRuleTextAgain()
  {
    var rules = await Rules.LoadAsync();
    using var owned = rules.Model;
    var requests = new List<CommunityAgentPromptUpdateRequest>();
    rules.Service.AgentPromptUpdateHandler = request =>
    {
      requests.Add(request);
      return Task.FromResult(rules.First);
    };
    rules.Text.Type(" \n ");
    rules.Service.AgentPromptPageHandler = _ => Task.FromException<CommunityAgentPromptsResponse>(
        new HttpRequestException("offline"));

    await rules.Model.SaveAgentPromptAsync("prompt-1", rules.Text, "unpublish", Token);

    Assert.Equal([new CommunityAgentPromptUpdateRequest(null, "unpublish")], requests);
    Assert.Null(rules.Text.Edited);
    Assert.Equal(rules.First.Prompt, rules.Text.Shown);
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

    public static async Task<Rules> LoadAsync()
    {
      var service = new ScriptedCommunitiesService();
      SeedLoadResponseSet(service, CreateDetailResponse(true, false, membershipRole: "moderator"));
      var first = CommunityAgentPromptPagingTests.Fixture().CommunityAgentPrompts[0] with { CanEditText = true };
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
      Text.Load(id, Model.AgentPrompts.FirstOrDefault(rule => rule.Id == id)?.Prompt);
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
