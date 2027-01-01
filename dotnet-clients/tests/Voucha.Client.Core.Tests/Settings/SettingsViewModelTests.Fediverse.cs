using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.FeatureFlags;
using Voucha.Client.Core.Settings;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.Core.Tests.Settings;

public sealed partial class SettingsViewModelTests
{
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task FederationPatchOnlySendsTheRequestedBoolean(bool enabled)
  {
    var handler = new RecordingHandler($$$"""
        {"user":{"id":"user-1","username":"alice","is_fediverse_federation_enabled":{{{JsonSerializer.Serialize(enabled)}}}}}
        """);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var client = new VouchaApiClient(http);
    var response = await client.UpdateUserAsync("user-1", new UpdateUserPrivacyBody(FediverseFederationEnabled: enabled),
        TestContext.Current.CancellationToken);
    Assert.Equal(enabled, response.User.FediverseFederationEnabled);
    Assert.Equal(HttpMethod.Patch, handler.Method);
    Assert.Equal("/api/v1/users/user-1", handler.PathAndQuery);
    using var body = JsonDocument.Parse(handler.RequestBody!);
    var field = Assert.Single(body.RootElement.EnumerateObject());
    Assert.Equal("is_fediverse_federation_enabled", field.Name);
    Assert.Equal(enabled, field.Value.GetBoolean());
  }

  [Fact]
  public async Task FederationUsesSavedUsernameAndLeavesDraftsAlone()
  {
    var token = TestContext.Current.CancellationToken;
    var service = new FakeSettingsService { UserTask = Account("alice", false), FederationUpdate = Account("alice", true) };
    using var flags = new FeatureFlagState(new EmptyFlags());
    using var model = new SettingsViewModel(service, sessionStore: SignedIn("user-1"),
        featureFlags: flags, config: new AppConfig(new Uri("https://api.example.test:9042/v1/")));
    await model.LoadAsync(token);
    var federation = model.Fediverse;
    Assert.False(federation.Visible);
    await federation.SaveAsync(true, token);
    Assert.Null(service.LastPrivacyUpdateBody);

    await flags.ApplyAuthoritativeRemoteAsync(new Dictionary<string, bool> { ["fediverse"] = true }, token);
    model.Username = "draft";
    model.ProfileMarkdown = "draft biography";
    Assert.True(federation.CanToggle);
    Assert.Equal("@alice@voucha.ai", federation.Address);
    await federation.SaveAsync(true, token);
    Assert.True(federation.Sharing);
    Assert.Equal("user-1", service.LastUpdatedUserIdOrSlug);
    Assert.Equal(new UpdateUserPrivacyBody(FediverseFederationEnabled: true), service.LastPrivacyUpdateBody);
    Assert.Equal("draft", model.Username);
    Assert.Equal("draft biography", model.ProfileMarkdown);
    await federation.SaveAsync(true, token);
    Assert.Equal(1, service.UserUpdateCount);
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task RenameAndFederationPatchKeepTheirOwnChanges(bool renameFirst)
  {
    var token = TestContext.Current.CancellationToken;
    var patch = new TaskCompletionSource<UserResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
    var reload = new TaskCompletionSource<UserResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
    var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var service = new FakeSettingsService { UserTask = Account("alice", true), FederationUpdate = patch.Task };
    using var flags = new FeatureFlagState(new EmptyFlags());
    await flags.ApplyAuthoritativeRemoteAsync(new Dictionary<string, bool> { ["fediverse"] = true }, token);
    using var model = new SettingsViewModel(service, sessionStore: SignedIn("user-1"), featureFlags: flags,
        config: new AppConfig(new Uri("https://api.test"), WebBaseUrl: new Uri("https://site.test")));
    await model.LoadAsync(token);
    var saving = model.Fediverse.SaveAsync(false, token);
    Assert.False(model.Fediverse.CanToggle);
    service.UserTask = reload.Task;
    service.UserFetchStarted = started;
    service.VerificationIdentity = new MyIdentityResponse(new User("user-1", "renamed"));
    model.Username = "renamed";
    var renaming = model.SaveIdentityAsync(token);
    await started.Task.WaitAsync(token);
    if (renameFirst)
    {
      reload.SetResult(await Account("renamed", true));
      await renaming;
      Assert.Equal("@renamed@site.test", model.Fediverse.Address);
      Assert.False(model.Fediverse.CanToggle);
    }
    patch.SetResult(await Account("alice", false));
    await saving;
    if (!renameFirst)
    {
      reload.SetResult(await Account("renamed", true));
      await renaming;
    }
    Assert.Equal("@renamed@site.test", model.Fediverse.Address);
    Assert.True(model.Fediverse.CanToggle);
    Assert.False(model.Fediverse.Sharing);
    Assert.True(model.Fediverse.HasNotice);
    Assert.Equal(1, service.UserUpdateCount);
  }

  [Fact]
  public async Task FederationReplyCannotChangeTheNextAccountsNameOrSharing()
  {
    var token = TestContext.Current.CancellationToken;
    var patch = new TaskCompletionSource<UserResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
    var session = SignedIn("user-1");
    var service = new FakeSettingsService { UserTask = Account("alice", true), FederationUpdate = patch.Task };
    using var model = new SettingsViewModel(service, sessionStore: session,
        config: new AppConfig(new Uri("https://api.test"), WebBaseUrl: new Uri("https://site.test")));
    await model.LoadAsync(token);
    var saving = model.Fediverse.SaveAsync(false, token);
    session.Change("user-2", 2);
    var next = new User("user-2", "bob", FediverseFederationEnabled: true);
    service.VerificationIdentity = new MyIdentityResponse(next);
    service.UserTask = Task.FromResult(new UserResponse(next));
    await model.LoadAsync(token);
    patch.SetResult(await Account("alice", false));
    await saving;
    Assert.Equal("@bob@site.test", model.Fediverse.Address);
    Assert.True(model.Fediverse.Sharing);
    Assert.False(model.Fediverse.HasNotice);
    Assert.Equal("user-1", service.LastUpdatedUserIdOrSlug);
  }

  [Fact]
  public async Task FederationRequiresSavedNameOnlyForOptInAndRollsBackOnFailure()
  {
    var token = TestContext.Current.CancellationToken;
    var service = new FakeSettingsService { UserTask = Account(null, false) };
    using var flags = new FeatureFlagState(new EmptyFlags());
    await flags.ApplyAuthoritativeRemoteAsync(new Dictionary<string, bool> { ["fediverse"] = true }, token);
    using var model = new SettingsViewModel(service, sessionStore: SignedIn("user-1"), featureFlags: flags);
    await model.LoadAsync(token);
    model.Username = "unsaved";
    var federation = model.Fediverse;
    Assert.True(federation.NeedsUsername);
    Assert.False(federation.CanToggle);
    await federation.SaveAsync(true, token);
    Assert.Null(service.LastPrivacyUpdateBody);
    service.UserTask = Account(null, true);
    await flags.ApplyAuthoritativeRemoteAsync(new Dictionary<string, bool>(), token);
    await model.LoadAsync(token);
    Assert.True(federation.CanToggle);
    service.FederationUpdate = Task.FromException<UserResponse>(new HttpRequestException());
    await federation.SaveAsync(false, token);
    Assert.True(federation.Sharing);
    Assert.True(federation.HasNotice);
    service.FederationUpdate = Account(null, false);
    await federation.SaveAsync(false, token);
    Assert.False(federation.Visible);
    Assert.True(federation.HasNotice);
    Assert.Equal(new UpdateUserPrivacyBody(FediverseFederationEnabled: false), service.LastPrivacyUpdateBody);
  }

  [Fact]
  public async Task FederationIgnoresRepeatedActionsAndRepliesFromAnEarlierSession()
  {
    var token = TestContext.Current.CancellationToken;
    var source = new TaskCompletionSource<UserResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
    var session = SignedIn("user-1");
    var service = new FakeSettingsService { UserTask = Account("alice", true), FederationUpdate = source.Task };
    using var model = new SettingsViewModel(service, sessionStore: session);
    await model.LoadAsync(token);
    var federation = model.Fediverse;
    var saving = federation.SaveAsync(false, token);
    Assert.False(federation.CanToggle);
    await federation.SaveAsync(false, token);
    Assert.Equal(1, service.UserUpdateCount);
    session.Change("user-1", 2);
    Assert.False(federation.Visible);
    await model.LoadAsync(token);
    source.SetResult(await Account("alice", false));
    await saving;
    Assert.True(federation.Sharing);
    Assert.False(federation.HasNotice);
  }

  private static Task<UserResponse> Account(string? username, bool enabled) =>
      Task.FromResult(new UserResponse(new User("user-1", username, FediverseFederationEnabled: enabled)));

  private sealed class EmptyFlags : IFeatureFlagOverrideStore
  {
    public Task<IReadOnlyDictionary<string, bool>> LoadAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyDictionary<string, bool>>(new Dictionary<string, bool>());
    public Task SaveAsync(IReadOnlyDictionary<string, bool> values, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;
  }
}
