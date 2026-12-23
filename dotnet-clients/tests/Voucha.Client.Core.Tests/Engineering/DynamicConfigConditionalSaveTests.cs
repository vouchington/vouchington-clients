using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Engineering;
using Voucha.Client.Core.FeatureFlags;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.Core.Tests.Engineering;

public sealed class DynamicConfigConditionalSaveTests
{
  private const string UpdateFailed = "Failed to update dynamic config: ";
  private const string HistoryMissing = "The setting changed, but its history entry is missing.";

  [Fact]
  public async Task ConflictKeepsTheDraftAndRetriesOnlyWhenAskedAgainstTheShownValue()
  {
    var token = TestContext.Current.CancellationToken;
    using var harness = new Harness();
    var field = await harness.SelectFlagsAsync(enabled: true);
    harness.Server.Reply(HttpStatusCode.Conflict, Fixture("conflict"));

    await harness.ViewModel.SaveBooleanAsync(field, false, token);

    AssertPatch("""{"config":{"fediverse":false},"expected":{"fediverse":true}}""", Assert.Single(harness.Server.Patches));
    Assert.False(field.BooleanValue);
    Assert.True(field.HasConflict);
    Assert.Equal("Stored value: Disabled", field.ConflictValueText);
    Assert.Equal(Conflict("Disabled"), harness.ViewModel.ErrorMessage);

    harness.Server.Reply(HttpStatusCode.OK, Fixture("no-op"));
    await harness.ViewModel.RetryAsync(field, token);

    Assert.Equal(2, harness.Server.Patches.Count);
    AssertPatch("""{"config":{"fediverse":false},"expected":{"fediverse":false}}""", harness.Server.Patches[1]);
    Assert.False(harness.ViewModel.Fields.Single(item => item.Name == "fediverse").HasConflict);
    Assert.Null(harness.ViewModel.ErrorMessage);
  }

  [Fact]
  public async Task RefreshReplacesTheConflictValueWithTheOneJustLoaded()
  {
    var token = TestContext.Current.CancellationToken;
    using var harness = new Harness();
    var field = await harness.SelectFlagsAsync(enabled: true);
    harness.Server.Reply(HttpStatusCode.Conflict, Fixture("conflict"));
    await harness.ViewModel.SaveBooleanAsync(field, false, token);

    var refreshed = await harness.SelectFlagsAsync(enabled: true);

    Assert.Equal("Stored value: Enabled", refreshed.ConflictValueText);
    Assert.False(refreshed.BooleanValue);
    harness.Server.Reply(HttpStatusCode.OK, Fixture("no-op"));
    harness.Server.Reply(HttpStatusCode.OK, History);
    await harness.ViewModel.RetryAsync(refreshed, token);
    AssertPatch("""{"config":{"fediverse":false},"expected":{"fediverse":true}}""", harness.Server.Patches[1]);
  }

  [Fact]
  public async Task TextConflictKeepsTheDraftAcrossARefresh()
  {
    var token = TestContext.Current.CancellationToken;
    using var harness = new Harness();
    var field = (await harness.SelectAsync(TextNamespace("off", "a")))[0];
    field.Draft = "observe";
    harness.Server.Reply(HttpStatusCode.Conflict, TextConflict("enforce"));
    await harness.ViewModel.SaveDraftAsync(field, token);

    Assert.Equal("observe", field.Draft);
    Assert.Equal("Stored value: enforce", field.ConflictValueText);
    Assert.Equal(Conflict("enforce"), harness.ViewModel.ErrorMessage);

    var refreshed = (await harness.SelectAsync(TextNamespace("log", "a")))[0];

    Assert.Equal("observe", refreshed.Draft);
    Assert.Equal("Stored value: log", refreshed.ConflictValueText);
    harness.Server.Reply(HttpStatusCode.Conflict, TextConflict("log"));
    await harness.ViewModel.RetryAsync(refreshed, token);
    AssertPatch("""{"config":{"mode":"observe"},"expected":{"mode":"log"}}""", harness.Server.Patches[1]);
  }

  [Fact]
  public async Task DirtyDraftComparesAgainstTheValueItStartedFromAfterAnotherSave()
  {
    var token = TestContext.Current.CancellationToken;
    using var harness = new Harness();
    var fields = await harness.SelectAsync(TextNamespace("off", "a"));
    fields[0].Draft = "observe";
    fields[1].Draft = "b";
    harness.Server.Reply(HttpStatusCode.OK, Update(TextNamespace("enforce", "b")));
    harness.Server.Reply(HttpStatusCode.OK, History);
    await harness.ViewModel.SaveDraftAsync(fields[1], token);

    harness.Server.Reply(HttpStatusCode.Conflict, TextConflict("enforce"));
    await harness.ViewModel.SaveDraftAsync(harness.ViewModel.Fields[0], token);

    AssertPatch("""{"config":{"note":"b"},"expected":{"note":"a"}}""", harness.Server.Patches[0]);
    AssertPatch("""{"config":{"mode":"observe"},"expected":{"mode":"off"}}""", harness.Server.Patches[1]);
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task ConflictedDraftThatMatchesTheLoadedValueSurvivesAnotherSave(bool refreshFirst)
  {
    var token = TestContext.Current.CancellationToken;
    using var harness = new Harness();
    var fields = await harness.SelectAsync(TextNamespace("off", "a"));
    harness.Server.Reply(HttpStatusCode.Conflict, TextConflict("enforce"));
    await harness.ViewModel.SaveDraftAsync(fields[0], token);
    if (refreshFirst) fields = await harness.SelectAsync(TextNamespace("off", "a"));

    fields[1].Draft = "b";
    harness.Server.Reply(HttpStatusCode.OK, Update(TextNamespace("enforce", "b")));
    harness.Server.Reply(HttpStatusCode.OK, History);
    await harness.ViewModel.SaveDraftAsync(fields[1], token);

    var conflicted = harness.ViewModel.Fields[0];
    Assert.True(conflicted.HasConflict);
    Assert.Equal("off", conflicted.Draft);
    harness.Server.Reply(HttpStatusCode.Conflict, TextConflict("enforce"));
    await harness.ViewModel.RetryAsync(conflicted, token);
    Assert.Equal("off", JsonNode.Parse(harness.Server.Patches[^1].Body!)!["config"]!["mode"]!.GetValue<string>());
  }

  [Theory]
  [InlineData(HttpStatusCode.OK, HttpStatusCode.OK)]
  [InlineData(HttpStatusCode.OK, HttpStatusCode.ServiceUnavailable)]
  [InlineData(HttpStatusCode.ServiceUnavailable, HttpStatusCode.OK)]
  public async Task SavedWithoutHistoryShowsTheSavedValueAndReloadsWithoutSavingAgain(
      HttpStatusCode reload, HttpStatusCode historyReload)
  {
    var token = TestContext.Current.CancellationToken;
    using var harness = new Harness();
    var field = await harness.SelectFlagsAsync(enabled: false);
    var requests = harness.Server.Requests.Count;
    harness.Server.Reply(HttpStatusCode.InternalServerError, Fixture("saved-without-history"));
    harness.Server.Reply(reload, Fixture("changed"));
    if (reload == HttpStatusCode.OK) harness.Server.Reply(historyReload, History);

    await harness.ViewModel.SaveBooleanAsync(field, true, token);

    Assert.Single(harness.Server.Patches);
    Assert.Equal(HttpMethod.Get, harness.Server.Requests[requests + 1].Method);
    Assert.Equal("/api/v1/dynamic-config/namespaces/feature-flags", harness.Server.Requests[requests + 1].Path);
    Assert.True(harness.ViewModel.Fields.Single(item => item.Name == "fediverse").BooleanValue);
    Assert.True(harness.Flags.EffectiveFlags["fediverse"]);
    Assert.Equal(HistoryMissing, harness.ViewModel.ErrorMessage);
  }

  [Fact]
  public async Task SavedWithoutHistoryKeepsNewerValuesOfOtherSharedFlagsWhenTheReloadFails()
  {
    var token = TestContext.Current.CancellationToken;
    using var harness = new Harness();
    var field = await harness.SelectFlagsAsync(enabled: false);
    await harness.Flags.ApplyAuthoritativeRemoteAsync(
        new Dictionary<string, bool> { ["fediverse"] = false, ["memberships"] = true }, token);
    harness.Server.Reply(HttpStatusCode.InternalServerError, Fixture("saved-without-history"));
    harness.Server.Reply(HttpStatusCode.ServiceUnavailable, "{}");

    await harness.ViewModel.SaveBooleanAsync(field, true, token);

    Assert.True(harness.Flags.RemoteFlags["fediverse"]);
    Assert.True(harness.Flags.RemoteFlags["memberships"]);
  }

  [Theory]
  [InlineData(HttpStatusCode.Conflict)]
  [InlineData(HttpStatusCode.InternalServerError)]
  public async Task OtherFailuresWithTheSameStatusRestoreTheValueWithoutReloading(HttpStatusCode status)
  {
    var token = TestContext.Current.CancellationToken;
    using var harness = new Harness();
    var field = await harness.SelectFlagsAsync(enabled: false);
    var requests = harness.Server.Requests.Count;
    harness.Server.Reply(status, """{"code":"SOMETHING_ELSE","current":{"fediverse":true}}""");

    await harness.ViewModel.SaveBooleanAsync(field, true, token);

    Assert.Equal(requests + 1, harness.Server.Requests.Count);
    Assert.False(field.BooleanValue);
    Assert.False(field.HasConflict);
    Assert.StartsWith(UpdateFailed, harness.ViewModel.ErrorMessage, StringComparison.Ordinal);
  }

  private const string History = """{"history":[]}""";

  private static string Conflict(string value) =>
      $"Another admin changed this setting or a related setting. The current value is {value}. Review it before saving again.";

  private static string Fixture(string outcome) =>
      ApiFixtureLoader.LoadResponse($"native.dynamic-config.update.{outcome}");

  private static string TextNamespace(string mode, string note) => """
      {"namespace":{"namespace":"text","label":"Text","description":"Text","field_count":2,"can_view":true,"can_update":true,
      "config":{"mode":"MODE","note":"NOTE"},"fields":[
      {"name":"mode","type":"string","description":"Mode","value":"MODE","default_value":"off"},
      {"name":"note","type":"string","description":"Note","value":"NOTE","default_value":"a"}]}}
      """.Replace("MODE", mode, StringComparison.Ordinal).Replace("NOTE", note, StringComparison.Ordinal);

  private static string TextConflict(string current) =>
      """{"code":"DYNAMIC_CONFIG_CONFLICT","message":"Changed","current":{"mode":"CURRENT"} }"""
          .Replace("CURRENT", current, StringComparison.Ordinal);

  private static string Update(string namespaceResponse)
  {
    var response = JsonNode.Parse(namespaceResponse)!.AsObject();
    response["changed"] = true;
    return response.ToJsonString();
  }

  private static void AssertPatch(string expected, RecordedRequest request) =>
      Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), JsonNode.Parse(request.Body!)), request.Body);

  private sealed record RecordedRequest(HttpMethod Method, string Path, string? Body);

  private sealed class Harness : IDisposable
  {
    private readonly HttpClient http;

    public Harness()
    {
      http = new HttpClient(Server) { BaseAddress = new Uri("https://api.test") };
      ViewModel = new DynamicConfigViewModel(new ApiDynamicConfigService(new VouchaApiClient(http)), Flags);
    }

    public ScriptedHandler Server { get; } = new();
    public FeatureFlagState Flags { get; } = new(new MemoryStore());
    public DynamicConfigViewModel ViewModel { get; }

    public async Task<IReadOnlyList<DynamicConfigFieldViewModel>> SelectAsync(string namespaceResponse)
    {
      Server.Reply(HttpStatusCode.OK, namespaceResponse);
      Server.Reply(HttpStatusCode.OK, History);
      var name = JsonNode.Parse(namespaceResponse)!["namespace"]!["namespace"]!.GetValue<string>();
      await ViewModel.SelectAsync(name, TestContext.Current.CancellationToken);
      return ViewModel.Fields;
    }

    // The update fixtures carry a whole namespace: "changed" holds true and "no-op" holds false.
    public async Task<DynamicConfigFieldViewModel> SelectFlagsAsync(bool enabled) =>
        (await SelectAsync(Fixture(enabled ? "changed" : "no-op"))).Single(field => field.Name == "fediverse");

    public void Dispose()
    {
      http.Dispose();
      Flags.Dispose();
    }
  }

  private sealed class ScriptedHandler : HttpMessageHandler
  {
    private readonly Queue<(HttpStatusCode Status, string Body)> replies = new();

    public List<RecordedRequest> Requests { get; } = [];
    public List<RecordedRequest> Patches => Requests.Where(request => request.Method == HttpMethod.Patch).ToList();

    public void Reply(HttpStatusCode status, string body) => replies.Enqueue((status, body));

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
      Requests.Add(new RecordedRequest(request.Method, request.RequestUri!.AbsolutePath, body));
      var (status, reply) = replies.Dequeue();
      return new HttpResponseMessage(status) { Content = new StringContent(reply, Encoding.UTF8, "application/json") };
    }
  }

  private sealed class MemoryStore : IFeatureFlagOverrideStore
  {
    public Task<IReadOnlyDictionary<string, bool>> LoadAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyDictionary<string, bool>>(new Dictionary<string, bool>());
    public Task SaveAsync(IReadOnlyDictionary<string, bool> values, CancellationToken cancellationToken = default) => Task.CompletedTask;
  }
}
