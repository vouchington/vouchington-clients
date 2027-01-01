using System.Net;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.FollowerDistributions;
using Voucha.Client.Core.Friends;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Settings;
using Voucha.Client.Core.Tests.Auth;
using Xunit;

namespace Voucha.Client.Core.Tests.Settings;

public sealed partial class SettingsViewModelTests
{
  private partial class FakeSettingsService
  {
    public List<long> ShareEpochs { get; } = [];
    public Task<UserResponse> ShareUpdate { get; set; } = ShareUser("nobody");

    public Task<UserResponse> UpdateSharesVisibilityAsync(string id, string audience, long sessionEpoch,
        CancellationToken cancellationToken = default)
    {
      ShareEpochs.Add(sessionEpoch);
      LastUpdatedUserIdOrSlug = id;
      LastPrivacyUpdateBody = new UpdateUserPrivacyBody(SharesVisibility: audience);
      return ShareUpdate;
    }
  }

  private static Task<UserResponse> ShareUser(string? value, string id = "user-1") =>
      Task.FromResult(new UserResponse(new User(id, "alice", SharesVisibility: value)));

  [Fact]
  public async Task SharePrivacyPatchOnlySendsChosenAudienceWithExpectedSessionEpoch()
  {
    using var handler = new ShareHandler();
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var service = new ApiSettingsService(new VouchaApiClient(http));
    var saved = await service.UpdateSharesVisibilityAsync("user-1", "nobody", 17, TestContext.Current.CancellationToken);
    Assert.Equal("nobody", saved.User.SharesVisibility);
    Assert.Equal(17, handler.Epoch);
    Assert.Equal("""{"shares_visibility":"nobody"}""", handler.Body);
    await service.UpdateUserAsync("user-1", new UpdateUserPrivacyBody(LikesVisibility: "users"),
        TestContext.Current.CancellationToken);
    Assert.Equal("""{"likes_visibility":"users"}""", handler.Body);
  }

  [Fact]
  public async Task ConfirmedShareChangeUpdatesDisclosureAndInvalidatesTheOldShare()
  {
    using var harness = new ShareSettings();
    await harness.LoadAsync();
    var row = harness.Row;
    Assert.Equal("followers", row.Value);
    Assert.Equal(UiMessageKey.SettingsPrivacySeeShares, row.LabelText.Key);
    Assert.Equal(["everyone", "users", "followers", "mutual_followers", "nobody"], row.Options.Select(option => option.Value));
    await harness.SaveAsync(row);
    Assert.Empty(harness.Service.ShareEpochs);

    using var oldShare = harness.Disclosure();
    Assert.False(oldShare.CanShare);
    await oldShare.CheckAudienceAsync(TestContext.Current.CancellationToken);
    Assert.True(oldShare.CanShare);
    Assert.Equal(UiMessageKey.NativeSwiftSettingsFollowers, oldShare.ProfileAudience);
    harness.Model.Username = "unsaved";
    row.Value = "nobody";
    await harness.SaveAsync(row);
    Assert.Equal("unsaved", harness.Model.Username);
    Assert.Equal("user-1", harness.Service.LastUpdatedUserIdOrSlug);
    Assert.Equal(harness.Store.Current.NativeSessionEpoch, Assert.Single(harness.Service.ShareEpochs));
    Assert.Equal(new UpdateUserPrivacyBody(SharesVisibility: "nobody"), harness.Service.LastPrivacyUpdateBody);
    Assert.False(oldShare.CanShare);
    Assert.Equal("nobody", harness.Store.Current.Identity?.SharesVisibility);
    harness.Handler.Audience = "nobody";
    using var current = harness.Disclosure();
    Assert.False(current.CanShare);
    await current.CheckAudienceAsync(TestContext.Current.CancellationToken);
    Assert.True(current.CanShare);
    Assert.Equal(UiMessageKey.NativeSwiftPresentationValuesNobody, current.ProfileAudience);
    harness.Model.OnUiLocaleChanged();
    Assert.Equal("nobody", harness.Row.Value);
  }

  [Theory]
  [InlineData(null)]
  [InlineData("unknown")]
  public async Task AbsentOrUnknownAudienceDoesNotDisplayOrSubmitADefault(string? value)
  {
    using var harness = new ShareSettings();
    harness.Service.UserTask = ShareUser(value);
    await harness.LoadAsync();
    Assert.DoesNotContain(harness.Model.PrivacySelections, row => row.Key == "shares_visibility");
    Assert.Empty(harness.Service.ShareEpochs);
  }

  [Theory]
  [InlineData("user-2", "nobody")]
  [InlineData("user-1", null)]
  [InlineData("user-1", "everyone")]
  [InlineData("user-1", "failure")]
  public async Task UnconfirmedAudienceRestoresTheOriginalValue(string id, string? value)
  {
    using var harness = new ShareSettings();
    harness.Service.ShareUpdate = value == "failure"
        ? Task.FromException<UserResponse>(new HttpRequestException("private"))
        : ShareUser(value, id);
    await harness.LoadAsync();
    harness.Row.Value = "nobody";
    await harness.SaveAsync(harness.Row);
    Assert.Equal("followers", harness.Row.Value);
    Assert.Equal("followers", harness.Store.Current.Identity?.SharesVisibility);
    Assert.True(harness.Row.IsEnabled);
    Assert.Equal(UiLocalization.English.Localize(UiMessageKey.NativeDotnetCsharpActionFailed), harness.Model.ErrorMessage);
  }

  [Fact]
  public async Task SaveCannotFollowTheSameAccountIntoAnotherSession()
  {
    using var harness = new ShareSettings();
    var pending = new TaskCompletionSource<UserResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
    harness.Service.ShareUpdate = pending.Task;
    await harness.LoadAsync();
    var row = harness.Row;
    row.Value = "nobody";
    var saving = harness.SaveAsync(row);
    Assert.False(row.IsEnabled);
    await harness.SaveAsync(row);
    await harness.Cookies.ClearAsync(TestContext.Current.CancellationToken);
    await harness.Store.RefreshAsync(TestContext.Current.CancellationToken);
    pending.SetResult(await ShareUser("nobody"));
    await saving;
    await harness.SaveAsync(row);
    Assert.Single(harness.Service.ShareEpochs);
    Assert.Equal("followers", harness.Store.Current.Identity?.SharesVisibility);
  }

  [Fact]
  public async Task OlderIdentityAndPrivacyReadsCannotOverwriteAConfirmedChange()
  {
    using var harness = new ShareSettings();
    await harness.LoadAsync();
    var token = TestContext.Current.CancellationToken;
    var pending = new TaskCompletionSource<UserResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
    harness.Service.ShareUpdate = pending.Task;
    harness.Row.Value = "nobody";
    var saving = harness.SaveAsync(harness.Row);

    var user = new TaskCompletionSource<UserResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
    harness.Service.UserTask = user.Task;
    harness.Service.UserFetchStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
    var loading = harness.Model.LoadAsync(token);
    await harness.Service.UserFetchStarted.Task.WaitAsync(token);
    harness.Handler.IdentityGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
    var refreshing = harness.Store.RefreshAsync(token);
    await harness.Handler.IdentityStarted.Task.WaitAsync(token);
    pending.SetResult(await ShareUser("nobody"));
    await saving;
    user.SetResult(await ShareUser("followers"));
    harness.Handler.IdentityGate.SetResult();
    await Task.WhenAll(loading, refreshing);

    Assert.Equal("nobody", harness.Store.Current.Identity?.SharesVisibility);
    Assert.Equal("nobody", harness.Row.Value);
    Assert.True(harness.Row.IsEnabled);
  }

  [Fact]
  public async Task ReplacedPrivacyRowCannotSave()
  {
    using var harness = new ShareSettings();
    await harness.LoadAsync();
    var stale = harness.Row;
    harness.Model.OnUiLocaleChanged();
    stale.Value = "everyone";
    await harness.SaveAsync(stale);
    Assert.Empty(harness.Service.ShareEpochs);
    Assert.Equal("followers", harness.Row.Value);
  }

  private sealed class ShareSettings : IDisposable
  {
    public ShareHandler Handler { get; } = new();
    private readonly HttpClient http;
    private readonly VouchaApiClient client;
    public FakeSettingsService Service { get; } = new() { UserTask = ShareUser("followers") };
    public SessionCookieJar Cookies { get; }
    public ISessionStore Store { get; }
    public SettingsViewModel Model { get; }
    public SettingsSelectionRowViewModel Row => Assert.Single(Model.PrivacySelections, row => row.Key == "shares_visibility");

    public ShareSettings()
    {
      http = new HttpClient(Handler) { BaseAddress = new Uri("https://api.test") };
      client = new VouchaApiClient(http);
      Cookies = new(new CookieContainer(), http.BaseAddress, new TestSessionCookiePersistence());
      Store = new CookieSessionStore(client, Cookies);
      Model = new SettingsViewModel(Service, sessionStore: Store);
    }

    public async Task LoadAsync()
    {
      await Store.RefreshAsync(TestContext.Current.CancellationToken);
      await Model.LoadAsync(TestContext.Current.CancellationToken);
    }

    public FollowerDistributionViewModel Disclosure() => new(new ApiFriendsService(client), client,
        FollowerDistributionTargetKind.Post, "post", Store);

    public Task SaveAsync(SettingsSelectionRowViewModel row) =>
        Model.UpdatePrivacySelectionAsync(row, TestContext.Current.CancellationToken);

    public void Dispose()
    {
      Model.Dispose();
      Cookies.Dispose();
      http.Dispose();
    }
  }

  private sealed class ShareHandler : HttpMessageHandler
  {
    public string Audience { get; set; } = "followers";
    public TaskCompletionSource? IdentityGate { get; set; }
    public TaskCompletionSource IdentityStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public long? Epoch { get; private set; }
    public string? Body { get; private set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      if (request.Method == HttpMethod.Patch)
      {
        Assert.Equal("/api/v1/users/user-1", request.RequestUri?.PathAndQuery);
        Body = await request.Content!.ReadAsStringAsync(cancellationToken);
        if (request.Options.TryGetValue(ClientMetadataHandler.ExpectedSessionEpoch, out var epoch)) Epoch = epoch;
        return new(HttpStatusCode.OK) { Content = new StringContent("""{"user":{"id":"user-1","shares_visibility":"nobody"}}""") };
      }
      if (IdentityGate is { } gate)
      {
        IdentityStarted.TrySetResult();
        await gate.Task.WaitAsync(cancellationToken);
      }
      return new(HttpStatusCode.OK)
      {
        Content = new StringContent($$$"""{"identity":{"id":"user-1","username":"alice","shares_visibility":"{{{Audience}}}"}}"""),
      };
    }
  }
}
