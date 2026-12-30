using Voucha.Client.Core.Api;
using Voucha.Client.Core.Settings;
using Xunit;

namespace Voucha.Client.Core.Tests.Settings;

public sealed partial class SettingsViewModelTests
{
  private partial class FakeSettingsService
  {
    public Task<MyIdentityResponse>? VerificationRefresh { get; set; }
    public MyIdentityResponse? VerificationIdentity { get; set; }
    public List<long> VerificationEpochs { get; } = [];
    public Task<IdentityVerificationSessionResponse> VerificationResponse { get; set; } =
        Task.FromResult(new IdentityVerificationSessionResponse(new Uri("https://verify.stripe.com/vs_test")));

    public Task<IdentityVerificationSessionResponse> ResumeIdentityVerificationAsync(
        long sessionEpoch, CancellationToken cancellationToken = default)
    {
      VerificationEpochs.Add(sessionEpoch);
      return VerificationResponse;
    }
  }

  private static FakeSettingsService VerificationService(string? status = "identity_pending") => new()
  {
    VerificationIdentity = new MyIdentityResponse(new User("user-1", "alice", VerificationStatus: status)),
  };

  [Theory]
  [InlineData(null, "user-1")]
  [InlineData("unverified", "user-1")]
  [InlineData("verified", "user-1")]
  [InlineData("identity_pending", "user-2")]
  [InlineData("identity_pending", null)]
  public async Task IdentityResumeRequiresPendingIdentityForCurrentAccount(string? status, string? member)
  {
    var fake = VerificationService(status);
    var sessions = SignedIn("user-1");
    sessions.Change(member, 2);
    using var model = new SettingsViewModel(fake, sessionStore: sessions);
    await model.LoadAsync(TestContext.Current.CancellationToken);
    Assert.False(model.IsIdentityVerificationPending);
    await model.ResumeIdentityVerificationAsync(_ => Task.FromResult(true), TestContext.Current.CancellationToken);
    Assert.Empty(fake.VerificationEpochs);
  }

  [Theory]
  [InlineData("http://verify.stripe.com/vs_test")]
  [InlineData("https://verify.stripe.com.example/vs_test")]
  [InlineData("https://checkout.stripe.com/vs_test")]
  [InlineData("https://verify.stripe.com:1234/vs_test")]
  [InlineData("https://user@verify.stripe.com/vs_test")]
  [InlineData("/relative")]
  public async Task IdentityResumeRejectsUntrustedUrls(string raw)
  {
    var fake = VerificationService();
    fake.VerificationResponse = Task.FromResult(new IdentityVerificationSessionResponse(new Uri(raw, UriKind.RelativeOrAbsolute)));
    using var model = new SettingsViewModel(fake, sessionStore: SignedIn("user-1"));
    var opened = new List<Uri>();
    await model.LoadAsync(TestContext.Current.CancellationToken);
    await model.ResumeIdentityVerificationAsync(url =>
    {
      opened.Add(url);
      return Task.FromResult(true);
    }, TestContext.Current.CancellationToken);
    Assert.Empty(opened);
    Assert.True(model.IdentityVerificationFailed);
  }

  [Theory]
  [InlineData(System.Net.HttpStatusCode.Conflict, "verified", false)]
  [InlineData(System.Net.HttpStatusCode.Conflict, "identity_pending", true)]
  [InlineData(System.Net.HttpStatusCode.ServiceUnavailable, "verified", true)]
  public async Task IdentityResumeConflictRefreshesJustTheAction(
      System.Net.HttpStatusCode refusal, string latest, bool pending)
  {
    var fake = VerificationService();
    using var model = new SettingsViewModel(fake, sessionStore: SignedIn("user-1"));
    await model.LoadAsync(TestContext.Current.CancellationToken);
    model.Username = "draft";
    fake.VerificationIdentity = VerificationService(latest).VerificationIdentity;
    fake.VerificationResponse = Task.FromException<IdentityVerificationSessionResponse>(new VouchaApiException(refusal, null));
    var opened = new List<Uri>();
    await model.ResumeIdentityVerificationAsync(url =>
    {
      opened.Add(url);
      return Task.FromResult(true);
    }, TestContext.Current.CancellationToken);
    Assert.Empty(opened);
    Assert.Single(fake.VerificationEpochs);
    Assert.Equal(pending, model.CanResumeIdentityVerification);
    Assert.Equal(pending, model.IdentityVerificationFailed);
    Assert.Equal("draft", model.Username);
  }

  [Fact]
  public async Task IdentityResumeConflictRefreshCannotHideTheNewSessionsPendingAction()
  {
    var fake = VerificationService();
    var sessions = SignedIn("user-1");
    using var model = new SettingsViewModel(fake, sessionStore: sessions);
    var cancellation = TestContext.Current.CancellationToken;
    await model.LoadAsync(cancellation);
    var blocked = new TaskCompletionSource<MyIdentityResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
    fake.VerificationRefresh = blocked.Task;
    fake.VerificationResponse = Task.FromException<IdentityVerificationSessionResponse>(
        new VouchaApiException(System.Net.HttpStatusCode.Conflict, null));
    var old = model.ResumeIdentityVerificationAsync(_ => Task.FromResult(false), cancellation);
    Assert.False(old.IsCompleted);
    fake.VerificationRefresh = null;
    sessions.Change("user-1", 2);
    await model.LoadAsync(cancellation);
    blocked.SetResult(new MyIdentityResponse(new User("user-1", "alice", VerificationStatus: "verified")));
    await old;
    Assert.True(model.CanResumeIdentityVerification);
    Assert.False(model.IdentityVerificationFailed);
  }

  [Theory]
  [InlineData("reload")]
  [InlineData("newSession")]
  [InlineData("dismissed")]
  [InlineData("unchanged")]
  public async Task IdentityResumeIgnoresDuplicateClicksAndStaleDestinations(string outcome)
  {
    var fake = VerificationService();
    var reply = new TaskCompletionSource<IdentityVerificationSessionResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
    fake.VerificationResponse = reply.Task;
    var sessions = SignedIn("user-1");
    using var model = new SettingsViewModel(fake, sessionStore: sessions);
    await model.LoadAsync(TestContext.Current.CancellationToken);
    Assert.Empty(fake.VerificationEpochs);
    Assert.True(model.CanResumeIdentityVerification);
    using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
    var opened = new List<Uri>();
    Task<bool> Open(Uri url)
    {
      opened.Add(url);
      return Task.FromResult(true);
    }
    var first = model.ResumeIdentityVerificationAsync(Open, lifetime.Token);
    Assert.False(model.CanResumeIdentityVerification);
    await model.ResumeIdentityVerificationAsync(Open, lifetime.Token);
    Assert.Equal(1L, Assert.Single(fake.VerificationEpochs));
    if (outcome == "newSession") sessions.Change("user-1", 2);
    if (outcome == "reload") await model.LoadAsync(lifetime.Token);
    if (outcome == "dismissed") await lifetime.CancelAsync();
    var destination = new Uri("https://verify.stripe.com/vs_test");
    reply.SetResult(new IdentityVerificationSessionResponse(destination));
    await first;
    if (outcome == "unchanged") Assert.Equal(destination, Assert.Single(opened));
    else Assert.Empty(opened);
    Assert.False(model.IdentityVerificationFailed);
  }
}
