using System.Net;
using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Settings;
using Xunit;

namespace Voucha.Client.Core.Tests.Settings;

public sealed partial class SettingsViewModelActionsTests
{
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task ApiKeyIssueSendsTheConfirmedProofAndShowsTheKey(bool rotate)
  {
    using var harness = await ApiKeyConfirmationHarness.CreateAsync();

    await harness.IssueAsync(rotate);

    Assert.Equal(["proof-1"], harness.Handler.Proofs);
    Assert.Equal([UiMessageKey.SettingsApiKeysReauthDescription], harness.Confirmation.Descriptions);
    Assert.Equal("issued-raw", harness.Model.ApiKeySecret);
    Assert.Null(harness.Model.ErrorMessage);
    // A created key puts the form back to its defaults; a rotation leaves the form alone.
    Assert.Equal(rotate ? "365" : "90", harness.Model.SelectedApiKeyLifetimeOption.ProtocolValue);
    Assert.Equal(rotate, harness.Model.SelectedApiKeyScopes.Contains("mcp.user:write"));
  }

  [Fact]
  public async Task ReloadStartedBeforeARotationCannotRestoreTheOldList()
  {
    var heldList = new TaskCompletionSource<ApiKeyListResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
    var heldPost = new TaskCompletionSource<ApiKeyCreationResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
    var service = new RecordingSettingsService();
    using var model = new SettingsViewModel(service);
    await model.LoadAsync(TestContext.Current.CancellationToken);
    var original = Assert.Single(model.ApiKeys);
    var replacement = original with { Id = "replacement" };
    service.FetchApiKeysOverride = count => count == 2
        ? heldList.Task
        : Task.FromResult(new ApiKeyListResponse([replacement], new PageInfo(null, false, null)));
    service.RotateApiKeyOverride = _ => heldPost.Task;

    var rotation = model.RotateApiKeyAsync(original, TestContext.Current.CancellationToken);
    var reload = model.LoadAsync(TestContext.Current.CancellationToken);
    heldPost.SetResult(new ApiKeyCreationResponse(replacement, "replacement-raw"));
    await rotation;
    heldList.SetResult(new ApiKeyListResponse([original], new PageInfo(null, false, null)));
    await reload;

    Assert.Equal("replacement", Assert.Single(model.ApiKeys).Id);
    Assert.Equal("replacement-raw", model.ApiKeySecret);
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task CancelledApiKeyConfirmationSendsNothingAndKeepsTheChoices(bool rotate)
  {
    using var harness = await ApiKeyConfirmationHarness.CreateAsync();
    harness.Confirmation.OnConfirm = async () =>
    {
      // Closing the confirmation modal brings the page back, which reloads it.
      await harness.Model.LoadAsync(TestContext.Current.CancellationToken);
      throw new TaskCanceledException();
    };

    await harness.IssueAsync(rotate);

    Assert.Empty(harness.Handler.Proofs);
    Assert.Null(harness.Model.ApiKeySecret);
    Assert.Null(harness.Model.ErrorMessage);
    Assert.Null(harness.Model.ApiKeyRotationNotice);
    Assert.Equal("Reader", harness.Model.ApiKeyLabel);
    Assert.Equal("365", harness.Model.SelectedApiKeyLifetimeOption.ProtocolValue);
    Assert.Equal(["mcp.user:write"], harness.Model.SelectedApiKeyScopes.Where(scope => scope == "mcp.user:write"));
    Assert.True(harness.Model.CanCreateApiKey);
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task RefusedApiKeyProofAsksAgainAndSendsTheSameChoices(bool rotate)
  {
    using var harness = await ApiKeyConfirmationHarness.CreateAsync();
    harness.Handler.Refusals = 1;
    harness.Confirmation.OnConfirm = () => harness.Model.LoadAsync(TestContext.Current.CancellationToken);

    await harness.IssueAsync(rotate);

    Assert.Equal(["proof-1", "proof-2"], harness.Handler.Proofs);
    Assert.Equal(harness.Handler.Choices[0], harness.Handler.Choices[1]);
    Assert.Equal("issued-raw", harness.Model.ApiKeySecret);
    Assert.Null(harness.Model.ErrorMessage);
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task AccountChangeDuringApiKeyConfirmationSendsNothing(bool rotate)
  {
    using var harness = await ApiKeyConfirmationHarness.CreateAsync();
    harness.Confirmation.IsCurrent = false;

    await harness.IssueAsync(rotate);

    Assert.Empty(harness.Handler.Proofs);
    Assert.Null(harness.Model.ApiKeySecret);
    Assert.Null(harness.Model.ErrorMessage);
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task ApiKeyRequestTimeoutStaysAnError(bool rotate)
  {
    using var harness = await ApiKeyConfirmationHarness.CreateAsync();
    harness.Confirmation.OnConfirm = () => throw new TaskCanceledException("timed out", new TimeoutException());

    await harness.IssueAsync(rotate);

    Assert.Equal("timed out", harness.Model.ErrorMessage);
  }

  [Theory]
  [InlineData(false, false)]
  [InlineData(true, false)]
  [InlineData(false, true)]
  [InlineData(true, true)]
  public async Task LosingTheAnswerToAnApiKeyRequestShowsAnErrorAndReadsTheListAgain(bool rotate, bool connectionLost)
  {
    using var harness = await ApiKeyConfirmationHarness.CreateAsync();
    harness.Handler.LostResponse = connectionLost ? new HttpRequestException("lost") : new TaskCanceledException();
    var listReads = harness.Service.FetchApiKeysCount;

    await harness.IssueAsync(rotate);

    Assert.Single(harness.Handler.Proofs);
    Assert.NotNull(harness.Model.ErrorMessage);
    Assert.Equal(listReads + 1, harness.Service.FetchApiKeysCount);
    Assert.Null(harness.Model.ApiKeySecret);
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task SessionChangeAfterARefusedProofAsksAndSendsNothingMore(bool rotate)
  {
    using var harness = await ApiKeyConfirmationHarness.CreateAsync();
    harness.Handler.Refusals = 1;
    // The session changes while the first request is out; Settings does not reload.
    harness.Handler.OnRequest = () => harness.Confirmation.Session = "account-b";

    await harness.IssueAsync(rotate);

    Assert.Single(harness.Confirmation.Descriptions);
    Assert.Single(harness.Handler.Proofs);
    Assert.Null(harness.Model.ErrorMessage);
    Assert.Null(harness.Model.ApiKeySecret);
  }

  private sealed class ApiKeyConfirmationHarness : IDisposable
  {
    private readonly HttpClient http;

    private ApiKeyConfirmationHarness()
    {
      http = new HttpClient(Handler) { BaseAddress = new Uri("https://api.test") };
      var api = new ApiSettingsService(new VouchaApiClient(http, Confirmation));
      var service = Service;
      service.CreateApiKeyOverride = () => api.CreateApiKeyAsync(service.LastCreatedApiKeyLabel!,
          service.LastCreatedApiKeyType!, service.LastCreatedApiKeyPermissions!,
          service.LastCreatedApiKeyLifetimeDays);
      service.RotateApiKeyOverride = id => api.RotateApiKeyAsync(id);
      service.PinAccountSessionOverride = api.PinAccountSession;
      Model = new SettingsViewModel(service);
    }

    public RecordingSettingsService Service { get; } = new();
    public ApiKeyIssueHandler Handler { get; } = new();
    public ApiKeyIssueConfirmation Confirmation { get; } = new();
    public SettingsViewModel Model { get; }

    public static async Task<ApiKeyConfirmationHarness> CreateAsync()
    {
      var harness = new ApiKeyConfirmationHarness();
      await harness.Model.LoadAsync(TestContext.Current.CancellationToken);
      harness.Model.ApiKeyLabel = "Reader";
      harness.Model.ApiKeyType = "mcp";
      harness.Model.SetApiKeyScopeSelected("mcp.user:write", true);
      harness.Model.SelectedApiKeyLifetimeOption =
          harness.Model.ApiKeyLifetimeOptions.Single(option => option.ProtocolValue == "365");
      Assert.True(harness.Model.CanCreateApiKey);
      return harness;
    }

    public Task IssueAsync(bool rotate) => rotate
        ? Model.RotateApiKeyAsync(Model.ApiKeys.Single(), TestContext.Current.CancellationToken)
        : Model.CreateApiKeyAsync(TestContext.Current.CancellationToken);

    public void Dispose()
    {
      Model.Dispose();
      http.Dispose();
    }
  }

  private sealed class ApiKeyIssueConfirmation : IAccountChangeConfirmation
  {
    public List<UiMessageKey?> Descriptions { get; } = [];
    public Func<Task>? OnConfirm { get; set; }
    public bool IsCurrent { get; set; } = true;
    public string Session { get; set; } = "account-a";

    public Func<bool> PinSession() => QueuedAccountChangeConfirmation.PinSession(() => Session);

    public async Task<AccountChangeProof> ConfirmAsync(
        UiMessageKey? description = null, CancellationToken cancellationToken = default)
    {
      Descriptions.Add(description);
      var number = Descriptions.Count;
      if (OnConfirm is { } confirm) await confirm();
      return new AccountChangeProof($"proof-{number}", () => IsCurrent);
    }
  }

  private sealed class ApiKeyIssueHandler : HttpMessageHandler
  {
    public int Refusals { get; set; }
    public Exception? LostResponse { get; set; }
    public Action? OnRequest { get; set; }
    public List<string> Proofs { get; } = [];
    public List<string> Choices { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
      var body = await request.Content!.ReadAsStringAsync(cancellationToken);
      using var json = JsonDocument.Parse(body);
      var proof = json.RootElement.GetProperty("re_auth_token").GetString()!;
      Proofs.Add(proof);
      Choices.Add(request.RequestUri!.AbsolutePath + body.Replace(proof, string.Empty, StringComparison.Ordinal));
      // The server has the request; only its answer is lost.
      OnRequest?.Invoke();
      if (LostResponse is { } lost) throw lost;
      var refused = Refusals-- > 0;
      var issued = new ApiKeyCreationResponse(
          new ApiKey("issued", "user-1", "voucha_mcp", "mcp", "Reader", ["mcp.user:write"],
              DateTimeOffset.UnixEpoch, null, null, DateTimeOffset.UnixEpoch), "issued-raw");
      return new HttpResponseMessage(refused ? HttpStatusCode.Forbidden : HttpStatusCode.Created)
      {
        Content = new StringContent(refused
            ? """{"code":"MFA_REAUTH_REQUIRED"}"""
            : JsonSerializer.Serialize(issued, VouchaApiJson.Options)),
        RequestMessage = request,
      };
    }
  }
}
