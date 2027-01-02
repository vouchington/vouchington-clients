using System.Net;
using System.Reflection;
using System.Text.Json;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Communities;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.App.Tests;

[Collection(MauiPageTestCollection.Name)]
public sealed class CommunityClassifierSlotPageTests
{
  private static CancellationToken Token => TestContext.Current.CancellationToken;

  [Fact]
  public async Task PersonalEvaluationsRequireServerPermissionEvenWithoutASponsoredSlot()
  {
    using var handler = new Handler();
    using var client = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var model = Create(client, out var page);
    await model.LoadSurfaceAsync("community-1", CommunityDetailSurfaceSection.AgentPrompts, Token);
    Assert.Empty(Buttons(page, "evals"));
    handler.Responses.Enqueue("""{"classifier_slot":null,"personal_evals_enabled":true}""");
    Click(page, "open");
    Assert.Equal("community-1", model.PersonalEvalCommunity);
    var called = new List<string>();
    var view = new CommunityClassifierSlotView(model, community =>
    {
      called.Add(community);
      return Task.CompletedTask;
    });
    var evals = Find<Button>(view, "evals");
    evals.SendClicked();
    Assert.Equal(["community-1"], called);
    handler.Responses.Enqueue(null);
    Click(page, "open");
    evals.SendClicked();
    Assert.Single(called);
    Assert.Null(model.PersonalEvalCommunity);
    Assert.Empty(Buttons(view, "evals"));
  }

  [Fact]
  public async Task ModeratorOpensStatusClaimsAndConfirmsReleaseFromTheRenderedPanel()
  {
    using var handler = new Handler();
    using var client = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var model = Create(client, out var page);
    await model.LoadSurfaceAsync("community-1", CommunityDetailSurfaceSection.AgentPrompts, Token);
    handler.Responses.Enqueue(Fixture("default"));
    Assert.Empty(handler.Requests);
    Click(page, "open");
    Assert.Contains("0 of 2", Find<Label>(page, "usage").Text, StringComparison.Ordinal);
    Assert.Empty(Buttons(page, "release"));
    handler.Responses.Enqueue(Fixture("claim"));
    handler.Responses.Enqueue(Fixture("claim"));
    Click(page, "claim");
    Assert.Equal("{}", Assert.Single(handler.Bodies));
    Assert.Contains("1 of 2", Find<Label>(page, "usage").Text, StringComparison.Ordinal);
    Assert.Empty(Buttons(page, "claim"));
    Click(page, "release");
    Assert.Contains("Releasing your slot pauses classifiers here.", Labels(page));
    var canceled = Find<Button>(page, "confirm");
    Click(page, "cancel");
    Click(page, "release");
    canceled.SendClicked();
    Assert.Equal(3, handler.Requests.Count);
    handler.Responses.Enqueue(Fixture("release"));
    handler.Responses.Enqueue("""{"classifier_slot":null}""");
    Click(page, "confirm");
    Assert.Equal(["GET", "PUT", "GET", "DELETE", "GET"], handler.Requests);
    Assert.Empty(Buttons(page, "release"));
    Assert.Empty(Buttons(page, "claim"));
    Assert.Contains("Slot released", Labels(page));
    Assert.Contains("Status · Unavailable", Labels(page));
  }

  [Fact]
  public async Task ClaimSurvivesDeniedRefreshAndRetryOnlyReadsTheSlot()
  {
    using var handler = new Handler();
    using var client = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var model = Create(client, out var page);
    await model.LoadSurfaceAsync("community-1", CommunityDetailSurfaceSection.AgentPrompts, Token);
    handler.Responses.Enqueue(Fixture("default"));
    Click(page, "open");
    handler.Responses.Enqueue(Fixture("claim"));
    handler.Responses.Enqueue(null);
    Click(page, "claim");

    Assert.Contains("Slot assigned", Labels(page));
    Assert.Contains("Status · Unavailable", Labels(page));
    handler.Responses.Enqueue(null);
    Click(page, "open");
    Assert.Contains("Slot assigned", Labels(page));
    Assert.Contains("Status · Unavailable", Labels(page));
    Assert.DoesNotContain("Could not update the classifier slot.", Labels(page));
    Assert.Empty(Buttons(page, "claim"));
    Assert.Empty(Buttons(page, "release"));
    Assert.Equal("Refresh", Find<Button>(page, "open").Text);
    handler.Responses.Enqueue(Fixture("claim"));
    Click(page, "open");
    Assert.Single(Buttons(page, "release"));
    Assert.DoesNotContain("Status · Unavailable", Labels(page));
    Assert.Equal(["GET", "PUT", "GET", "GET", "GET"], handler.Requests);
  }

  [Fact]
  public async Task MoveNamesTheSourceAndRechecksTheSlotAfterARejection()
  {
    using var handler = new Handler();
    using var client = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var model = Create(client, out var page);
    await model.LoadSurfaceAsync("community-1", CommunityDetailSurfaceSection.AgentPrompts, Token);
    handler.Responses.Enqueue("""
        {"classifier_slot":{"active":false,"owned":false,"can_move":true,"can_claim":false,
          "can_release":false,"limit":1,"used":1,"blocked_reason":"limit_reached",
          "move_sources":[{"name":"Source community","slug":"previous"}]}}
        """);
    Click(page, "open");
    Assert.Contains("Source community", Labels(page));
    Assert.Contains("All your slots are in use.", Labels(page));
    Assert.Contains("previous", Find<Button>(page, "move").Text, StringComparison.Ordinal);
    Click(page, "move");
    Assert.Contains("Moving a slot here pauses classifiers in the community it comes from.", Labels(page));
    Assert.Contains("Source community", Labels(page));
    Assert.Single(handler.Requests);
    handler.Responses.Enqueue(null);
    handler.Responses.Enqueue(Fixture("default"));
    Click(page, "confirm");
    Assert.Equal(["GET", "PUT", "GET"], handler.Requests);
    Assert.Equal("""{"from_community_slug":"previous"}""", Assert.Single(handler.Bodies));
    Assert.Contains("Could not update the classifier slot.", Labels(page));
    Assert.Single(Buttons(page, "claim"));
    Assert.Empty(Buttons(page, "move"));
  }

  private static CommunityDetailViewModel Create(HttpClient client, out CommunityAgentPromptsPage page)
  {
    DispatcherProvider.SetCurrent(new ImmediateTimerDispatcherProvider(ImmediateTimerStart.StopAfterTick));
    _ = new Application { Resources = { ["UiLocaleVersion"] = 0 } };
    var service = DispatchProxy.Create<ICommunitiesService, Proxy>();
    ((Proxy)service).Api = new ApiCommunitiesService(new VouchaApiClient(client));
    var session = new Session();
    var model = new CommunityDetailViewModel(service, session);
    page = new CommunityAgentPromptsPage(model, session);
    return model;
  }

  private static string Fixture(string name) =>
      File.ReadAllText(ContractPaths.ApiFixture($"responses/web.communities.classifier-slot.{name}.json"));

  private static T Find<T>(Element page, string id) where T : Element =>
      Assert.Single(VisualTreeElements.Descendants<T>(page), item => item.AutomationId == $"classifier-slot-{id}");

  private static IEnumerable<Button> Buttons(Element page, string id) =>
      VisualTreeElements.Descendants<Button>(page).Where(button => button.AutomationId == $"classifier-slot-{id}");

  private static IEnumerable<string> Labels(Element page) =>
      VisualTreeElements.Descendants<Label>(page).Select(label => label.Text);

  private static void Click(Element page, string id) => Find<Button>(page, id).SendClicked();

  public class Proxy : CommunityServiceProxy
  {
    public ApiCommunitiesService Api { get; set; } = null!;
    protected override object? Invoke(MethodInfo? method, object?[]? args) => method?.Name switch
    {
      nameof(ICommunitiesService.FetchAgentPromptsPageAsync) => Task.FromResult(JsonSerializer.Deserialize<CommunityAgentPromptsResponse>(
          File.ReadAllText(ContractPaths.ApiFixture("responses/web.communities.agent-prompts.default.json")), VouchaApiJson.Options)!),
      nameof(ICommunitiesService.FetchClassifierSlotAsync) or nameof(ICommunitiesService.ClaimClassifierSlotAsync) or
          nameof(ICommunitiesService.ReleaseClassifierSlotAsync) => method.Invoke(Api, args),
      _ => base.Invoke(method, args),
    };
  }

  private sealed class Handler : HttpMessageHandler
  {
    public Queue<string?> Responses { get; } = [];
    public List<string> Requests { get; } = [];
    public List<string> Bodies { get; } = [];
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      Assert.Equal("/api/v1/communities/community-1/classifier-slot", request.RequestUri!.PathAndQuery);
      Requests.Add(request.Method.Method);
      if (request.Content is { } content) Bodies.Add(await content.ReadAsStringAsync(cancellationToken));
      var result = Responses.Dequeue();
      return new HttpResponseMessage(result is null ? HttpStatusCode.Forbidden : HttpStatusCode.OK)
      {
        Content = new StringContent(result ?? """{"message":"private"}"""),
      };
    }
  }

  private sealed class Session : ISessionStore
  {
    public event EventHandler<SessionChangedEventArgs>? SessionChanged { add { } remove { } }
    public SessionSnapshot Current { get; } = new(new User("moderator-1", "moderator", Roles: ["moderator"]));
    public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task SignOutAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
  }
}
