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

  private sealed class Handler : HttpMessageHandler
  {
    public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public List<string> Methods { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      Methods.Add(request.Method.Method);
      if (request.Method == HttpMethod.Put) throw new HttpRequestException("fixture-only-demo");
      var admit = request.Method == HttpMethod.Post;
      if (admit)
      {
        Started.TrySetResult();
        await Release.Task;
      }
      var example = admit ? "run" : "options";
      return new HttpResponseMessage(HttpStatusCode.OK)
      {
        Content = new StringContent(File.ReadAllText(ContractPaths.ApiFixture($"responses/native.personal-evals.{example}.json"))),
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
