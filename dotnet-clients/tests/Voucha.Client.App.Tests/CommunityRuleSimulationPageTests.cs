using System.Net;
using System.Reflection;
using System.Text.Json.Nodes;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Communities;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.App.Tests;

[Collection(MauiPageTestCollection.Name)]
public sealed partial class CommunityRuleSimulationPageTests
{
  private const string NoMatches = "No projected matches.";

  [Fact]
  public async Task RunningSendsTheChosenOptionsAndListsOnlyFlaggedPosts()
  {
    var (handler, model, page) = await MountAsync();
    using var owned = model;
    var run = Find<Button>(page, "community-rule-simulation-run");
    Assert.False(run.IsEnabled);
    Find<Entry>(page, "community-agent-prompt-id").Text = "prompt-1";
    var ruleEditor = Find<Editor>(page, "community-agent-prompt-text-editor");
    ruleEditor.Text = "Unsaved rule edit";
    handler.Results = """
        [{"post_id":"a","title":"Both title","content_excerpt":"Both excerpt","flagged":true,"post_type":"text","approved_at":"2026-07-01T00:00:00Z"},
         {"post_id":"b","title":"","content_excerpt":"Excerpt alone","flagged":true,"post_type":"text","approved_at":"2026-07-01T00:00:00Z"},
         {"post_id":"c","title":"Title alone","content_excerpt":"","flagged":true,"post_type":"text","approved_at":"2026-07-01T00:00:00Z"},
         {"post_id":"d","title":"Passed","content_excerpt":"Passed","flagged":false,"post_type":"text","approved_at":"2026-07-01T00:00:00Z"}]
        """;

    run.SendClicked();
    await WaitAsync(() => Texts(page).Contains("Title alone"));

    AssertJson("""{"prompt_id":"prompt-1","time_window_hours":168,"limit":25}""", handler.Bodies[0]);
    Assert.Equal(["Both title", "Both excerpt", "Excerpt alone", "Title alone"], PostTexts(page));
    Assert.DoesNotContain(NoMatches, Texts(page));
    Assert.Equal("Unsaved rule edit", ruleEditor.Text);

    Find<Editor>(page, "community-rule-simulation-text").Text = "Flag referral spam";
    Find<Picker>(page, "community-rule-simulation-hours").SelectedIndex = 2;
    Find<Entry>(page, "community-rule-simulation-limit").Text = "";
    handler.Results = "[]";
    run.SendClicked();
    await WaitAsync(() => Texts(page).Contains(NoMatches));

    AssertJson("""{"prompt_id":"prompt-1","prompt":"Flag referral spam","time_window_hours":720}""", handler.Bodies[1]);
    Assert.Empty(PostTexts(page));

    handler.Fails = true;
    run.SendClicked();
    await WaitAsync(() => model.HasError);
    Assert.DoesNotContain(NoMatches, Texts(page));
    Assert.DoesNotContain("Simulation sample. Posts: 0. Flagged: 0.", Texts(page));
    Assert.Equal("Unsaved rule edit", ruleEditor.Text);
  }

  [Theory]
  [InlineData("0")]
  [InlineData("51")]
  [InlineData("ten")]
  public async Task ALimitTheServerWouldRefuseDisablesTheRun(string limit)
  {
    var (_, model, page) = await MountAsync();
    using var owned = model;
    Find<Entry>(page, "community-agent-prompt-id").Text = "prompt-1";
    var run = Find<Button>(page, "community-rule-simulation-run");
    Assert.True(run.IsEnabled);

    Find<Entry>(page, "community-rule-simulation-limit").Text = limit;

    Assert.False(run.IsEnabled);
    Assert.DoesNotContain(NoMatches, Texts(page));
  }

  [Fact]
  public async Task ChoosingAnotherRuleClearsTheTypedTextAndTheResult()
  {
    var (_, model, page) = await MountAsync();
    using var owned = model;
    var id = Find<Entry>(page, "community-agent-prompt-id");
    id.Text = "prompt-1";
    var text = Find<Editor>(page, "community-rule-simulation-text");
    text.Text = "Changed for this rule";
    Find<Button>(page, "community-rule-simulation-run").SendClicked();
    await WaitAsync(() => Texts(page).Contains(NoMatches));

    id.Text = "prompt-2";

    Assert.Equal(string.Empty, text.Text);
    Assert.DoesNotContain(NoMatches, Texts(page));
  }

  [Theory]
  [InlineData("text")]
  [InlineData("hours")]
  [InlineData("limit")]
  public async Task EditingAnOptionDropsTheResultAndALateAnswer(string option)
  {
    var (handler, model, page) = await MountAsync();
    using var owned = model;
    Find<Entry>(page, "community-agent-prompt-id").Text = "prompt-1";
    var run = Find<Button>(page, "community-rule-simulation-run");
    void Edit()
    {
      if (option == "text") Find<Editor>(page, "community-rule-simulation-text").Text += "x";
      else if (option == "hours") Find<Picker>(page, "community-rule-simulation-hours").SelectedIndex ^= 1;
      else Find<Entry>(page, "community-rule-simulation-limit").Text += "0";
    }
    Find<Entry>(page, "community-rule-simulation-limit").Text = "2";

    run.SendClicked();
    await WaitAsync(() => Texts(page).Contains(NoMatches));
    Edit();
    Assert.DoesNotContain(NoMatches, Texts(page));

    var answer = new TaskCompletionSource();
    handler.Gate = answer.Task;
    run.SendClicked();
    await WaitAsync(() => model.IsSimulatingRule);
    Edit();
    answer.SetResult();
    await WaitAsync(() => !model.IsSimulatingRule);

    Assert.Equal(2, handler.Bodies.Count);
    Assert.Null(model.RuleSimulation);
    Assert.DoesNotContain(NoMatches, Texts(page));
  }

  [Fact]
  public async Task TypedTextStaysForItsAccountAndCommunityOnly()
  {
    var session = new Session();
    var (_, model, page) = await MountAsync(session);
    using var owned = model;
    Find<Entry>(page, "community-agent-prompt-id").Text = "prompt-1";
    var text = Find<Editor>(page, "community-rule-simulation-text");

    text.Text = "Draft";
    session.SignIn("moderator-1");
    await model.LoadSurfaceAsync("community-1", CommunityDetailSurfaceSection.AgentPrompts, TestContext.Current.CancellationToken);
    Assert.Equal("Draft", text.Text);

    session.SignIn("moderator-2");
    Assert.Equal(string.Empty, text.Text);

    text.Text = "Second draft";
    await model.LoadSurfaceAsync("community-2", CommunityDetailSurfaceSection.AgentPrompts, TestContext.Current.CancellationToken);
    Assert.Equal(string.Empty, text.Text);
  }

  private static async Task<(SimulationHandler, CommunityDetailViewModel, CommunityAgentPromptsPage)> MountAsync(
      Session? signedIn = null)
  {
    DispatcherProvider.SetCurrent(new ImmediateTimerDispatcherProvider(ImmediateTimerStart.StopAfterTick));
    UiCopy.UseLocalization(UiLocalization.English);
    var application = new Application { Resources = { ["UiLocaleVersion"] = 0 } };
    // Bound copy is a dynamic resource, which the app fills from the same keys.
    foreach (var key in UiMessageKey.All) application.Resources[key.Value] = UiLocalization.English.Localize(key);
    var handler = new SimulationHandler();
    var service = DispatchProxy.Create<ICommunitiesService, SimulationProxy>();
    ((SimulationProxy)service).Api = new ApiCommunitiesService(
        new VouchaApiClient(new HttpClient(handler) { BaseAddress = new Uri("https://api.test") }));
    var session = signedIn ?? new Session();
    var model = new CommunityDetailViewModel(service, session);
    var page = new CommunityAgentPromptsPage(model, session);
    await model.LoadSurfaceAsync("community-1", CommunityDetailSurfaceSection.AgentPrompts, TestContext.Current.CancellationToken);
    return (handler, model, page);
  }

  private static T Find<T>(Element page, string id) where T : Element =>
      Assert.Single(VisualTreeElements.Descendants<T>(page), item => item.AutomationId == id);

  private static IEnumerable<string?> Texts(Element page) =>
      VisualTreeElements.Descendants<Label>(page).Select(label => label.Text);

  private static IEnumerable<string?> PostTexts(Element page) =>
      VisualTreeElements.Descendants<VerticalStackLayout>(page)
          .Where(view => view.AutomationId == "community-rule-simulation-post")
          .SelectMany(Texts)
          .ToArray();

  private static void AssertJson(string expected, string actual) =>
      Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), JsonNode.Parse(actual)), actual);

  private static async Task WaitAsync(Func<bool> done)
  {
    for (var attempt = 0; attempt < 100 && !done(); attempt++) await Task.Delay(10);
    Assert.True(done());
  }

  public class SimulationProxy : CommunityServiceProxy
  {
    public ApiCommunitiesService Api { get; set; } = null!;
    protected override object? Invoke(MethodInfo? method, object?[]? args) => method?.Name switch
    {
      nameof(ICommunitiesService.FetchAgentPromptsPageAsync) => Api.FetchAgentPromptsPageAsync((string)args![0]!, (string?)args[1], (int)args[2]!, (CancellationToken)args[3]!),
      nameof(ICommunitiesService.SimulateAutomodAsync) => Api.SimulateAutomodAsync((string)args![0]!, (CommunityAutomodSimulationRequest)args[1]!, (CancellationToken)args[2]!),
      _ => base.Invoke(method, args),
    };
  }

  private sealed class SimulationHandler : HttpMessageHandler
  {
    public string Results { get; set; } = "[]";
    public bool Fails { get; set; }
    public Task Gate { get; set; } = Task.CompletedTask;
    public List<string> Bodies { get; } = [];
    public List<string> Updates { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      if (request.Method == HttpMethod.Patch)
      {
        Updates.Add(await request.Content!.ReadAsStringAsync(cancellationToken));
        return Json("{}");
      }
      if (request.Method != HttpMethod.Post)
      {
        return Json(File.ReadAllText(ContractPaths.ApiFixture("responses/web.communities.agent-prompts.default.json")));
      }
      Bodies.Add(await request.Content!.ReadAsStringAsync(cancellationToken));
      await Gate;
      if (Fails) return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) { Content = new StringContent("{}") };
      var body = JsonNode.Parse(File.ReadAllText(ContractPaths.ApiFixture("responses/web.communities.automod-simulate.default.json")))!;
      body["results"] = JsonNode.Parse(Results);
      return Json(body.ToJsonString());
    }

    private static HttpResponseMessage Json(string content) => new(HttpStatusCode.OK) { Content = new StringContent(content) };
  }

  private sealed class Session : ISessionStore
  {
    public event EventHandler<SessionChangedEventArgs>? SessionChanged;
    public SessionSnapshot Current { get; private set; } = new(new User("moderator-1", "moderator", Roles: ["moderator"]));
    public void SignIn(string id)
    {
      Current = new(new User(id, "moderator", Roles: ["moderator"]));
      SessionChanged?.Invoke(this, new SessionChangedEventArgs(Current));
    }
    public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task SignOutAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
  }
}
