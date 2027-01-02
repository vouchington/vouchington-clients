using System.Net;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Communities;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.Core.Tests.Communities;

public sealed class PersonalEvalTests
{
  private static CancellationToken Token => TestContext.Current.CancellationToken;

  [Fact]
  public async Task ARepeatedCursorStopsPagingAndDuplicateOrCrossAccountAdmissionsAreIgnored()
  {
    using var handler = new Handler();
    using var client = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var session = new Session();
    using var model = new PersonalEvalViewModel(new VouchaApiClient(client), session, "test-community");
    await model.RefreshAsync();
    Assert.True(model.MoreSuites);
    await model.RefreshAsync(older: true);
    Assert.False(model.MoreSuites);
    var suite = Assert.Single(model.Suites);
    var key = Assert.Single(model.Keys);
    Assert.True(key.Supports(suite));
    Assert.True((key with { Provider = "openrouter" }).Supports(suite with { Provider = "typesafe" }));
    Assert.False((key with { Provider = "gemini" }).Supports(suite));
    Assert.False(key.Supports(suite with { Provider = "unknown" }));
    await model.RunAsync(suite.Id, "unknown");
    await model.CreateAsync("rule", "sample", false, "unknown");
    await model.SaveAsync("openai", "short");
    var pending = model.RunAsync(suite.Id, key.Id);
    await handler.Started.Task.WaitAsync(Token);
    await model.RunAsync(suite.Id, key.Id);
    await model.RefreshAsync();
    Assert.True(model.Busy);
    await session.SignOutAsync(Token);
    handler.Release.TrySetResult();
    await pending;
    Assert.Equal(["GET", "GET", "POST"], handler.Methods);
    Assert.Null(model.Queued);
    Assert.Null(model.Notice);
    Assert.Empty(model.Keys);
    Assert.Empty(model.Suites);
    Assert.False(model.IsCurrent);
  }

  [Fact]
  public async Task FailureClearsActionsAndDoesNotEchoProviderInput()
  {
    using var handler = new Handler();
    using var client = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var model = new PersonalEvalViewModel(new VouchaApiClient(client), new Session(), "test-community");
    await model.RefreshAsync();
    var key = Assert.Single(model.Keys);
    const string sample = "fixture-only-demo";
    Assert.DoesNotContain(sample, VouchaApiEndpoints.SaveEvalKey("test-community", "openai", sample).ToString(),
        StringComparison.Ordinal);
    await model.SaveAsync("openai", sample);
    Assert.Equal(UiMessageKey.ExtractedCommunitiesPersonalEvalsFailed, model.Error);
    Assert.Null(model.Options);
    Assert.Empty(model.Keys);
    await model.RemoveAsync(key.Id);
    Assert.Equal(["GET", "PUT"], handler.Methods);
  }

  [Fact]
  public async Task OnlyKnownSuitesLoadCasesAndAQueuedRunRefreshesTheSelection()
  {
    using var handler = new Handler();
    using var client = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var model = new PersonalEvalViewModel(new VouchaApiClient(client), new Session(), "test-community");
    await model.RefreshAsync();
    var suite = Assert.Single(model.Suites);
    var key = Assert.Single(model.Keys);
    var run = Assert.Single(model.Options!.Runs);
    Assert.Equal(suite.Id, run.SetId);
    Assert.Equal(suite.ClassifierSlug, run.ClassifierSlug);
    Assert.Equal(suite.Production, run.Model);
    Assert.Equal(1, run.Passed);
    Assert.Equal("completed", run.Status);
    Assert.Equal(["custom"], suite.SourceVisibilities);
    await model.LoadCasesAsync("unknown");
    await model.LoadCasesAsync(suite.Id);
    Assert.Equal(suite.Id, model.Selected);
    Assert.False(model.MoreCases);
    Assert.Equal([null, "rule_action_changed", "source_deleted"], model.Cases.Select(row => row.SkipReason));
    var eligible = model.Cases[0];
    Assert.True(eligible.Required);
    Assert.True(eligible.PilotAvailable);
    Assert.Equal(["a"], eligible.ExpectedLabels);
    Assert.Equal("a", Assert.Single(eligible.CandidateSnapshot).GetProperty("key").GetString());
    Assert.Equal("The train leaves at nine.", eligible.InputSnapshot.GetProperty("body").GetString());
    Assert.NotNull(model.Cases[2].SourceDeletedAt);
    Assert.Empty(model.Cases[2].CandidateSnapshot);
    await model.LoadCasesAsync(suite.Id, older: true);
    handler.Release.TrySetResult();
    await model.RunAsync(suite.Id, key.Id);
    Assert.Equal("00000000-0000-7000-8000-000000009104", model.Queued);
    Assert.Equal(UiMessageKey.ExtractedCommunitiesPersonalEvalsQueued, model.Notice);
    Assert.Null(model.Selected);
    Assert.Empty(model.Cases);
    Assert.Equal(["GET", "GET", "POST", "GET"], handler.Methods);
  }

  [Fact]
  public async Task OwnerRemovalRefreshesKeysWithoutCommunityAccess()
  {
    using var handler = new Handler();
    using var client = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var model = new PersonalEvalViewModel(new VouchaApiClient(client), new Session());
    await model.RefreshAsync();
    var key = Assert.Single(model.Keys);
    await model.RemoveAsync("unknown");
    await model.RemoveAsync(key.Id);
    Assert.Equal(UiMessageKey.ExtractedCommunitiesPersonalEvalsRemoved, model.Notice);
    Assert.Empty(model.Keys);
    Assert.Null(model.Options);
    Assert.Equal(["GET", "DELETE", "GET"], handler.Methods);
  }

  [Fact]
  public async Task RefusalsKeepActionsAvailableUntilAccessIsLost()
  {
    using var handler = new Handler();
    using var client = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var model = new PersonalEvalViewModel(new VouchaApiClient(client), new Session(), "test-community");
    await model.RefreshAsync();
    var suite = Assert.Single(model.Suites);
    var key = Assert.Single(model.Keys);
    handler.Refusals.Enqueue(HttpStatusCode.BadRequest);
    handler.Refusals.Enqueue(HttpStatusCode.TooManyRequests);
    handler.Refusals.Enqueue(HttpStatusCode.BadRequest);
    await model.SaveAsync("openai", "fixture-only-demo");
    Assert.Equal(UiMessageKey.NativePersonalEvalsKeyRejected, model.Error);
    await model.CreateAsync("Trains", "Express", false, "record_only");
    Assert.Equal(UiMessageKey.SharedRateLimitRetryLater, model.Error);
    await model.RunAsync(suite.Id, key.Id);
    Assert.Equal(UiMessageKey.EvalsCasesRuleActionChanged, model.Error);
    Assert.Null(model.Queued);
    Assert.Same(key, Assert.Single(model.Keys));
    Assert.Equal(["GET", "PUT", "POST", "POST"], handler.Methods);
    await model.RefreshAsync();
    Assert.Null(model.Error);
    handler.Refusals.Enqueue(HttpStatusCode.Forbidden);
    await model.RunAsync(suite.Id, key.Id);
    Assert.Null(model.Options);
    Assert.Empty(model.Keys);
    Assert.Equal(["GET", "PUT", "POST", "POST", "GET", "POST"], handler.Methods);
  }

  private sealed class Handler : HttpMessageHandler
  {
    public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public Queue<HttpStatusCode> Refusals { get; } = new();
    public List<string> Methods { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      Methods.Add(request.Method.Method);
      if (Refusals.TryDequeue(out var status))
      {
        return new HttpResponseMessage(status)
        {
          Content = new StringContent(request.Method == HttpMethod.Put ? """{"message":"fixture-only-demo"}""" :
              """{"code":"EVAL_CASES_RULE_ACTION_CHANGED","message":"fixture-only-demo"}"""),
        };
      }
      if (request.Method == HttpMethod.Put) throw new HttpRequestException("fixture-only-demo");
      var admit = request.Method == HttpMethod.Post;
      if (admit)
      {
        Started.TrySetResult();
        await Release.Task;
      }
      var example = request.RequestUri!.AbsolutePath switch
      {
        "/api/v1/my/eval-provider-keys" => "my-keys",
        "/api/v1/my/eval-provider-keys/00000000-0000-7000-8000-000000009101" => "remove-key",
        "/api/v1/evals/00000000-0000-7000-8000-000000009102/cases" => "cases",
        _ => admit ? "run" : "options",
      };
      return new HttpResponseMessage(HttpStatusCode.OK)
      {
        Content = new StringContent(example == "my-keys" && Methods.Contains("DELETE") ? """{"results":[]}""" :
            File.ReadAllText(ContractPaths.ApiFixture($"responses/native.personal-evals.{example}.json"))),
      };
    }
  }

  private sealed class Session : ISessionStore
  {
    public SessionSnapshot Current { get; private set; } = SessionSnapshotForTests.Authenticated;
    public event EventHandler<SessionChangedEventArgs>? SessionChanged;
    public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task SignOutAsync(CancellationToken cancellationToken = default)
    {
      Current = SessionSnapshot.Anonymous;
      SessionChanged?.Invoke(this, new(Current));
      return Task.CompletedTask;
    }
  }
}
