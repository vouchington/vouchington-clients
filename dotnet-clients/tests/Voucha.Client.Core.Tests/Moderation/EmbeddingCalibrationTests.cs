using System.Net;
using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Moderation;
using Voucha.Client.Core.Navigation;
using Voucha.Client.Core.Tests.Api;
using Voucha.Client.Core.Tests.Support;
using Xunit;

namespace Voucha.Client.Core.Tests.Moderation;

public sealed class EmbeddingCalibrationTests
{
  private const CalibrationField Topic = CalibrationField.TopicDistance;
  private static string Fixture(string suffix) => ApiFixtureLoader.LoadResponse($"native.calibration.{suffix}");

  [Theory]
  [InlineData(false, "administrator")]
  [InlineData(true, "moderator")]
  [InlineData(true, "developer")]
  public void CalibrationRequiresAdministrator(bool authenticated, string role)
  {
    using var handler = new RecordingHandler("{}");
    using var http = Http(handler);
    var client = new VouchaApiClient(http);
    using var model = new ModerationAppealsViewModel(new ApiModerationService(client),
        new NavigationViewer(authenticated, [role], IdentityId: "account-a"),
        calibrationClient: client, sessionStore: new ConfirmationSessionStore());
    Assert.Null(model.Calibration);
    Assert.Empty(handler.Requests);
  }

  [Fact]
  public async Task ReportSampleLabelAndConfirmedApplyUseOnlyServerSuggestion()
  {
    var token = TestContext.Current.CancellationToken;
    using var handler = new RecordingHandler(new[] { "report", "sample", "label", "apply" }
        .Select(name => new RecordedResponse(Fixture(name))));
    using var http = Http(handler);
    using var staff = Admin(http);
    var model = Assert.IsType<EmbeddingCalibrationViewModel>(staff.Calibration);
    await model.LoadAsync(Topic, token);
    var old = Assert.Single(model.Report!.Rows);
    Assert.False(model.CanApply);
    await model.SampleAsync(token);
    await model.LabelAsync(old, CalibrationLabel.Same, token);
    Assert.Equal(2, handler.Requests.Count);
    await model.LabelAsync(Assert.Single(model.Report!.Rows), CalibrationLabel.Same, token);
    Assert.True(model.CanApply);
    await model.ApplyAsync((_, _) => Task.FromResult(false), token);
    Assert.Equal(3, handler.Requests.Count);
    await model.ApplyAsync((field, value) =>
    {
      Assert.Equal(Topic, field);
      Assert.Equal(0.1251, value);
      return Task.FromResult(true);
    }, token);
    Assert.False(model.CanApply);
    Assert.Equal(UiMessageKey.EvalsThresholdApplied, model.Status?.Key);
    Assert.Equal("/api/v1/embedding-calibration?field=topic_distance", handler.Requests[0].PathAndQuery);
    Assert.Equal(["samples", "labels", "applied-thresholds"],
        handler.Requests.Skip(1).Select(item => item.PathAndQuery!.Split('/')[^1]));
    using var label = JsonDocument.Parse(handler.Requests[2].Body!);
    Assert.Equal("same", label.RootElement.GetProperty("label").GetString());
    Assert.Equal(old.Id, label.RootElement.GetProperty("id").GetString());
    using var body = JsonDocument.Parse(handler.RequestBody!);
    Assert.Equal("topic_distance", body.RootElement.GetProperty("field").GetString());
    Assert.Equal(0.1251, body.RootElement.GetProperty("threshold").GetDouble());
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task ChangingSessionOrSelectionInvalidatesOutstandingConfirmation(bool sessionChange)
  {
    var token = TestContext.Current.CancellationToken;
    using var handler = new RecordingHandler(Fixture("label"));
    using var http = Http(handler);
    var session = new DeletionSessionStore();
    session.Change("account-a", 1);
    using var staff = Admin(http, session);
    var model = staff.Calibration!;
    await model.LoadAsync(Topic, token);
    var answer = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
    var pending = model.ApplyAsync((_, _) => answer.Task, token);
    Assert.False(pending.IsCompleted);
    await model.ApplyAsync((_, _) => throw new InvalidOperationException(), token);
    if (sessionChange) session.Change("account-a", 2);
    else await model.LoadAsync(CalibrationField.BanEvasionSimilarity, token);
    answer.SetResult(true);
    await pending;
    Assert.All(handler.Requests, item => Assert.Equal(HttpMethod.Get, item.Method));
    if (sessionChange) Assert.Null(model.Report);
    else Assert.EndsWith("field=ban_evasion_similarity", handler.PathAndQuery, StringComparison.Ordinal);
  }

  [Fact]
  public async Task ConflictRequiresReloadBeforeApplyAndStalePairsCannotBeLabelled()
  {
    var token = TestContext.Current.CancellationToken;
    using var handler = new RecordingHandler([
        new RecordedResponse(Fixture("label")),
        new RecordedResponse("""{"message":"Server conflict"}""", HttpStatusCode.Conflict),
        new RecordedResponse(Fixture("report").Replace("\"stale\": false", "\"stale\": true", StringComparison.Ordinal)),
    ]);
    using var http = Http(handler);
    using var staff = Admin(http);
    var model = staff.Calibration!;
    await model.LoadAsync(Topic, token);
    await model.ApplyAsync((_, _) => Task.FromResult(true), token);
    Assert.Equal(UiMessageKey.EvalsCalibrationRefreshSuggestion, model.Status?.Key);
    Assert.False(model.CanApply);
    Assert.Null(model.Report);
    await model.LoadAsync(Topic, token);
    await model.LabelAsync(Assert.Single(model.Report!.Rows), CalibrationLabel.Skip, token);
    Assert.Equal(3, handler.Requests.Count);
  }

  [Theory]
  [InlineData("""{"error":{"code":"THRESHOLD_DENIED","message":"Threshold update denied"}}""", "Threshold update denied")]
  [InlineData("""{"message":"   "}""", null)]
  [InlineData("invalid error body", null)]
  public async Task ApplyRefusalDisplaysOnlyAnActionableServerMessage(string body, string? expected)
  {
    using var handler = new RecordingHandler([new(Fixture("label")), new(body, HttpStatusCode.Forbidden)]);
    using var http = Http(handler);
    using var staff = Admin(http);
    var model = staff.Calibration!;
    var token = TestContext.Current.CancellationToken;
    await model.LoadAsync(Topic, token);
    await model.ApplyAsync((_, _) => Task.FromResult(true), token);
    Assert.Null(model.Report);
    Assert.False(model.CanApply);
    Assert.Equal(expected ?? UiLocalization.English.Localize(UiMessageKey.NativeDotnetCsharpActionFailed),
        UiLocalization.English.Resolve(model.Status!.Value));
  }

  [Fact]
  public async Task FailedSessionRenewalDuringApplyClearsTheReportAndAllowsAReload()
  {
    using var handler = new ExpiredSessionHandler();
    using var http = Http(handler);
    using var staff = Admin(http);
    var model = staff.Calibration!;
    var token = TestContext.Current.CancellationToken;
    await model.LoadAsync(Topic, token);
    Assert.True(model.CanApply);
    await model.ApplyAsync((_, _) => Task.FromResult(true), token);
    Assert.False(model.IsBusy);
    Assert.False(model.CanApply);
    Assert.Null(model.Report);
    Assert.Equal(UiMessageKey.NativeDotnetCsharpActionFailed, model.Status?.Key);
    await model.LoadAsync(Topic, token);
    Assert.True(model.CanApply);
    Assert.Null(model.Status);
  }

  private sealed class ExpiredSessionHandler : HttpMessageHandler
  {
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        request.Method == HttpMethod.Get
            ? Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Fixture("label")) })
            : Task.FromException<HttpResponseMessage>(new UnauthorizedAccessException());
  }

  private static HttpClient Http(HttpMessageHandler handler) => new(handler) { BaseAddress = new Uri("https://api.test") };

  private static ModerationAppealsViewModel Admin(HttpClient http, Core.Auth.ISessionStore? session = null)
  {
    var client = new VouchaApiClient(http);
    return new(new ApiModerationService(client), new NavigationViewer(true, ["administrator"], IdentityId: "account-a"),
        calibrationClient: client, sessionStore: session ?? new ConfirmationSessionStore());
  }
}
