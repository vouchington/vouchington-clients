using System.Net;
using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Settings;
using Voucha.Client.Core.Tests.Support;
using Xunit;

namespace Voucha.Client.Core.Tests.Settings;

public sealed partial class SettingsViewModelActionsTests
{
  [Fact]
  public async Task AccountDeletionSendsTheConfirmedProofInTheConfirmingSession()
  {
    using var harness = await AccountDeletionHarness.CreateAsync();

    Assert.True(await harness.DeleteAsync());

    Assert.Equal(["DELETE /api/v1/users/user-1 proof-1 session 7"], harness.Handler.Requests);
    Assert.Equal([UiMessageKey.SettingsDeleteAccountReauthDescription], harness.Confirmation.Descriptions);
    Assert.Null(harness.Model.ErrorMessage);
  }

  [Fact]
  public async Task CancelledAccountDeletionSendsNothingAndKeepsThePhrase()
  {
    using var harness = await AccountDeletionHarness.CreateAsync();
    harness.Confirmation.OnConfirm = async () =>
    {
      // Closing the confirmation modal brings the page back, which reloads it.
      await harness.Model.LoadAsync(TestContext.Current.CancellationToken);
      throw new TaskCanceledException();
    };

    Assert.False(await harness.DeleteAsync());

    Assert.Empty(harness.Handler.Requests);
    Assert.Null(harness.Model.ErrorMessage);
    Assert.Equal("delete my account", harness.Model.DeleteConfirmation);
    Assert.True(harness.Model.CanDeleteAccount);
    // Reloading afterwards, as reopening the screen does, starts nothing by itself.
    await harness.Model.LoadAsync(TestContext.Current.CancellationToken);
    Assert.Single(harness.Confirmation.Descriptions);
  }

  [Fact]
  public async Task RefusedDeletionProofAsksAgainAndThenDeletes()
  {
    using var harness = await AccountDeletionHarness.CreateAsync();
    harness.Handler.Refusals = 1;
    harness.Confirmation.OnConfirm = () => harness.Model.LoadAsync(TestContext.Current.CancellationToken);

    Assert.True(await harness.DeleteAsync());

    Assert.Equal(
        ["DELETE /api/v1/users/user-1 proof-1 session 7", "DELETE /api/v1/users/user-1 proof-2 session 7"],
        harness.Handler.Requests);
    Assert.Null(harness.Model.ErrorMessage);
  }

  [Fact]
  public async Task ASessionSwitchAfterARefusedProofOpensNoSecondDialog()
  {
    using var harness = await AccountDeletionHarness.CreateAsync();
    harness.Handler.Refusals = 1;
    // Only the live session changes: the page and the session store have not caught up.
    harness.Handler.OnRequest = () =>
    {
      harness.Confirmation.SessionChanged = true;
      return Task.CompletedTask;
    };

    Assert.False(await harness.DeleteAsync());

    Assert.Single(harness.Confirmation.Descriptions);
    Assert.Single(harness.Handler.Requests);
    Assert.Null(harness.Model.ErrorMessage);
  }

  [Fact]
  public async Task AProofArrivingWhileTheSameAccountReloadsStillDeletes()
  {
    using var harness = await AccountDeletionHarness.CreateAsync();
    var identity = new TaskCompletionSource<MyIdentityResponse>();
    var reload = Task.CompletedTask;
    harness.Confirmation.OnConfirm = () =>
    {
      harness.Service.FetchMyIdentityOverride = _ => identity.Task;
      reload = harness.Model.LoadAsync(TestContext.Current.CancellationToken);
      return Task.CompletedTask;
    };

    Assert.True(await harness.DeleteAsync());

    Assert.Single(harness.Handler.Requests);
    identity.SetResult(RecordingSettingsService.CreateIdentity("user-1"));
    await reload;
  }

  [Theory]
  [InlineData("proof-expired")]
  [InlineData("account")]
  [InlineData("session")]
  [InlineData("signed-out")]
  public async Task AChangeWhileConfirmingSendsNothingAndShowsNoError(string change)
  {
    using var harness = await AccountDeletionHarness.CreateAsync();
    // The dialog can wait behind another one, so its proof may belong to whoever signed in meanwhile.
    harness.Confirmation.OnConfirm = () =>
    {
      if (change == "proof-expired") harness.Confirmation.IsCurrent = false;
      else harness.Session.Change(change == "account" ? "user-2" : change == "session" ? "user-1" : null,
          change == "session" ? 8 : 7);
      return Task.CompletedTask;
    };

    Assert.False(await harness.DeleteAsync());

    Assert.Empty(harness.Handler.Requests);
    Assert.Null(harness.Model.ErrorMessage);
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task AnAccountChangeBeforeTheRetrySendsNothingMore(bool duringSecondConfirmation)
  {
    using var harness = await AccountDeletionHarness.CreateAsync();
    harness.Handler.Refusals = 1;
    if (duringSecondConfirmation)
    {
      harness.Confirmation.OnConfirm = () =>
      {
        if (harness.Confirmation.Descriptions.Count == 2) harness.Session.Change("user-2", 8);
        return Task.CompletedTask;
      };
    }
    else
    {
      harness.Handler.OnRequest = () =>
      {
        harness.Session.Change("user-2", 8);
        return Task.CompletedTask;
      };
    }

    Assert.False(await harness.DeleteAsync());

    Assert.Single(harness.Handler.Requests);
    Assert.Equal(duringSecondConfirmation ? 2 : 1, harness.Confirmation.Descriptions.Count);
    Assert.Null(harness.Model.ErrorMessage);
  }

  [Fact]
  public async Task AnAccountChangeBeforeTheDeletionStartsAsksNothing()
  {
    using var harness = await AccountDeletionHarness.CreateAsync();
    harness.Session.Change("user-2", 8);

    Assert.False(await harness.DeleteAsync());

    Assert.Empty(harness.Confirmation.Descriptions);
    Assert.Empty(harness.Handler.Requests);
  }

  [Fact]
  public async Task AnAccountChangeSeenByTheReloadDropsThePhraseAndSendsNothing()
  {
    using var harness = await AccountDeletionHarness.CreateAsync();
    harness.Confirmation.OnConfirm = async () =>
    {
      harness.Service.FetchMyIdentityOverride = _ => Task.FromResult(RecordingSettingsService.CreateIdentity("user-2"));
      await harness.Model.LoadAsync(TestContext.Current.CancellationToken);
    };

    Assert.False(await harness.DeleteAsync());

    Assert.Empty(harness.Handler.Requests);
    Assert.Equal(string.Empty, harness.Model.DeleteConfirmation);
    Assert.False(harness.Model.CanDeleteAccount);
    Assert.Null(harness.Model.ErrorMessage);
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task ACancellationAfterTheRequestLeftIsShownAsAnError(bool reloadFindsTheSessionGone)
  {
    using var harness = await AccountDeletionHarness.CreateAsync();
    harness.Handler.OnRequest = async () =>
    {
      if (reloadFindsTheSessionGone)
      {
        harness.Service.FetchMyIdentityOverride = _ =>
            Task.FromException<MyIdentityResponse>(new VouchaApiException(HttpStatusCode.Unauthorized, null));
        await harness.Model.LoadAsync(TestContext.Current.CancellationToken);
      }
      throw new OperationCanceledException("interrupted");
    };

    Assert.False(await harness.DeleteAsync());

    Assert.Single(harness.Handler.Requests);
    Assert.Equal("interrupted", harness.Model.ErrorMessage);
  }

  [Fact]
  public async Task DeletionStillSignsOutWhenTheReloadFindsTheSessionGone()
  {
    using var harness = await AccountDeletionHarness.CreateAsync();
    harness.Handler.OnRequest = async () =>
    {
      harness.Service.FetchMyIdentityOverride = _ =>
          Task.FromException<MyIdentityResponse>(new VouchaApiException(HttpStatusCode.Unauthorized, null));
      await harness.Model.LoadAsync(TestContext.Current.CancellationToken);
    };

    Assert.True(await harness.DeleteAsync());
  }

  [Fact]
  public async Task DeletionCannotBeStartedTwiceOrWithoutALoadedAccount()
  {
    using var harness = await AccountDeletionHarness.CreateAsync();
    harness.Confirmation.OnConfirm = async () =>
    {
      Assert.False(harness.Model.CanDeleteAccount);
      Assert.False(await harness.DeleteAsync());
    };
    Assert.True(await harness.DeleteAsync());
    Assert.Single(harness.Handler.Requests);

    var service = new RecordingSettingsService();
    using var unloaded = new SettingsViewModel(service, sessionStore: SettingsViewModelTests.SignedIn("user-1"));
    unloaded.DeleteConfirmation = "delete my account";
    Assert.False(await unloaded.DeleteAccountAsync(TestContext.Current.CancellationToken));
    Assert.Equal(0, service.DeleteUserCallCount);
  }

  [Fact]
  public async Task AccountDeletionRequestTimeoutStaysAnError()
  {
    using var harness = await AccountDeletionHarness.CreateAsync();
    harness.Confirmation.OnConfirm = () => throw new TaskCanceledException("timed out", new TimeoutException());

    Assert.False(await harness.DeleteAsync());

    Assert.Equal("timed out", harness.Model.ErrorMessage);
  }

  private sealed class AccountDeletionHarness : IDisposable
  {
    private readonly HttpClient http;

    private AccountDeletionHarness()
    {
      http = new HttpClient(Handler) { BaseAddress = new Uri("https://api.test") };
      var api = new ApiSettingsService(new VouchaApiClient(http, Confirmation));
      Service.DeleteUserOverride = () => api.DeleteUserAsync(Service.LastDeletedUserId!, Service.LastDeletionBinding!);
      Service.PinAccountSessionOverride = api.PinAccountSession;
      Session.Change("user-1", 7);
      Model = new SettingsViewModel(Service, sessionStore: Session);
    }

    public AccountDeletionHandler Handler { get; } = new();
    public AccountDeletionConfirmation Confirmation { get; } = new();
    public RecordingSettingsService Service { get; } = new();
    public DeletionSessionStore Session { get; } = new();
    public SettingsViewModel Model { get; }

    public static async Task<AccountDeletionHarness> CreateAsync()
    {
      var harness = new AccountDeletionHarness();
      await harness.Model.LoadAsync(TestContext.Current.CancellationToken);
      harness.Model.DeleteConfirmation = "delete my account";
      return harness;
    }

    public Task<bool> DeleteAsync() => Model.DeleteAccountAsync(TestContext.Current.CancellationToken);

    public void Dispose()
    {
      Model.Dispose();
      http.Dispose();
    }
  }

  private sealed class AccountDeletionConfirmation : IAccountChangeConfirmation
  {
    public List<UiMessageKey?> Descriptions { get; } = [];
    public Func<Task>? OnConfirm { get; set; }
    public bool IsCurrent { get; set; } = true;
    public bool SessionChanged { get; set; }

    public Func<bool> PinSession() => () => !SessionChanged;

    public async Task<AccountChangeProof> ConfirmAsync(
        UiMessageKey? description = null, CancellationToken cancellationToken = default)
    {
      Descriptions.Add(description);
      var number = Descriptions.Count;
      if (OnConfirm is { } confirm) await confirm();
      return new AccountChangeProof($"proof-{number}", () => IsCurrent);
    }
  }

  private sealed class AccountDeletionHandler : HttpMessageHandler
  {
    public int Refusals { get; set; }
    public Func<Task>? OnRequest { get; set; }
    public List<string> Requests { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
      using var json = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
      request.Options.TryGetValue(ClientMetadataHandler.ExpectedSessionEpoch, out var epoch);
      Requests.Add($"{request.Method} {request.RequestUri!.AbsolutePath} " +
          $"{json.RootElement.GetProperty("re_auth_token").GetString()} session {epoch}");
      if (OnRequest is { } onRequest) await onRequest();
      var refused = Refusals-- > 0;
      return new HttpResponseMessage(refused ? HttpStatusCode.Forbidden : HttpStatusCode.Accepted)
      {
        Content = new StringContent(refused ? """{"code":"MFA_REAUTH_REQUIRED"}""" : """{"logout":true}"""),
        RequestMessage = request,
      };
    }
  }
}
