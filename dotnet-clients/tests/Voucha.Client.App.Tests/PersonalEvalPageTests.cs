using System.Net;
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
public sealed class PersonalEvalPageTests
{
  private const string Root = "/api/v1/communities/test-community/personal-evals";
  private const string Keys = "/api/v1/my/eval-provider-keys";
  private const string Suite = "00000000-0000-7000-8000-000000009102";

  [Fact]
  public async Task RendersSkippedReasonsAndOnlyPostsWhenTheModeratorChoosesARun()
  {
    using var handler = new Handler("options", "cases", "older", "run", null);
    using var client = Client(handler);
    using var model = new PersonalEvalViewModel(new VouchaApiClient(client), new Session(), "test-community");
    var page = new PersonalEvalPage(model);
    await model.RefreshAsync();
    Click(page, "cases");
    Assert.Contains(UiCopy.Localize(UiMessageKey.EvalsNotRunningRuleActionChanged), Labels(page));
    Assert.Contains(UiCopy.Localize(UiMessageKey.EvalsNotRunningSourceDeleted), Labels(page));
    Assert.DoesNotContain("[source deleted]", Labels(page));
    Click(page, "older");
    Assert.Equal(2, model.Suites.Count);
    Assert.False(model.MoreSuites);
    Assert.Equal([$"GET {Root}", $"GET /api/v1/evals/{Suite}/cases", $"GET {Root}?before={Suite}"], handler.Requests);
    Buttons(page, "run").First().SendClicked();
    Assert.Equal($"POST {Root}", handler.Requests[^2]);
    Assert.Equal($"GET {Root}", handler.Requests[^1]);
    Assert.Equal(UiMessageKey.ExtractedCommunitiesPersonalEvalsQueued, model.Notice);
    Assert.Equal(UiMessageKey.ExtractedCommunitiesPersonalEvalsRefreshFailed, model.Error);
    Assert.Empty(Buttons(page, "run"));
    Assert.Empty(model.Keys);
  }

  [Fact]
  public async Task ProviderSaveClearsPasswordAndSuiteCreationNeverStartsARun()
  {
    using var handler = new Handler("options", "save-key", "options", "create-suite", "options");
    using var client = Client(handler);
    using var model = new PersonalEvalViewModel(new VouchaApiClient(client), new Session(), "test-community");
    var page = new PersonalEvalPage(model);
    await model.RefreshAsync();
    var field = Assert.Single(VisualTreeElements.Descendants<Entry>(page));
    Assert.True(field.IsPassword);
    Assert.False(Assert.Single(Buttons(page, "save")).IsEnabled);
    field.Text = "fixture-only-demo";
    Click(page, "save");
    Assert.True(string.IsNullOrEmpty(field.Text));
    Assert.Equal(UiMessageKey.ExtractedCommunitiesPersonalEvalsSaved, model.Notice);
    foreach (var editor in VisualTreeElements.Descendants<Editor>(page))
      editor.Text = editor.AutomationId == "eval-rule" ? "Mentions train travel" : "The train leaves at nine.";
    Click(page, "create");
    Assert.Equal(UiMessageKey.ExtractedCommunitiesPersonalEvalsCreated, model.Notice);
    Assert.Equal([$"GET {Root}", $"PUT {Root}", $"GET {Root}", $"POST {Root}/suites", $"GET {Root}"], handler.Requests);
  }

  [Fact]
  public async Task OwnerCanRemoveWithoutCommunityAndExpiredActionsDoNotCrossSessions()
  {
    using var handler = new Handler("my-keys", "remove-key", "my-keys");
    using var client = Client(handler);
    var session = new Session();
    using var model = new PersonalEvalViewModel(new VouchaApiClient(client), session);
    var page = new PersonalEvalPage(model);
    await model.RefreshAsync();
    Assert.Empty(Buttons(page, "save"));
    Click(page, "remove");
    Assert.Equal(UiMessageKey.ExtractedCommunitiesPersonalEvalsRemoved, model.Notice);
    var stale = Assert.Single(Buttons(page, "remove"));
    await session.SignOutAsync(TestContext.Current.CancellationToken);
    Assert.Empty(model.Keys);
    stale.SendClicked();
    Assert.Equal([$"GET {Keys}", $"DELETE {Keys}/00000000-0000-7000-8000-000000009101", $"GET {Keys}"], handler.Requests);
  }

  private static HttpClient Client(Handler handler)
  {
    DispatcherProvider.SetCurrent(new ImmediateTimerDispatcherProvider(ImmediateTimerStart.StopAfterTick));
    _ = new Application { Resources = { ["UiLocaleVersion"] = 0 } };
    return new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
  }

  private static IEnumerable<Button> Buttons(Element page, string id) =>
      VisualTreeElements.Descendants<Button>(page).Where(button => button.AutomationId == $"eval-{id}");

  private static IEnumerable<string> Labels(Element page) =>
      VisualTreeElements.Descendants<Label>(page).Select(label => label.Text);

  private static void Click(Element page, string id) => Assert.Single(Buttons(page, id)).SendClicked();

  private sealed class Handler(params string?[] examples) : HttpMessageHandler
  {
    public List<string> Requests { get; } = [];
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      var example = examples[Requests.Count];
      Requests.Add($"{request.Method} {request.RequestUri!.PathAndQuery}");
      return Task.FromResult(new HttpResponseMessage(example is null ? HttpStatusCode.Forbidden : HttpStatusCode.OK)
      {
        Content = new StringContent(example is null ? "{}" :
            File.ReadAllText(ContractPaths.ApiFixture($"responses/native.personal-evals.{example}.json"))),
      });
    }
  }

  private sealed class Session : ISessionStore
  {
    public event EventHandler<SessionChangedEventArgs>? SessionChanged;
    public SessionSnapshot Current { get; private set; } = new(new User("owner", "owner"));
    public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task SignOutAsync(CancellationToken cancellationToken = default)
    {
      Current = SessionSnapshot.Anonymous;
      SessionChanged?.Invoke(this, new SessionChangedEventArgs(Current));
      return Task.CompletedTask;
    }
  }
}
