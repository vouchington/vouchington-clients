using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Settings;
using Xunit;

namespace Voucha.Client.Core.Tests.Settings;

public sealed partial class SettingsViewModelTests
{
  private static NativeMembershipOverview MicrosoftOverview => new(null, [], new([], 0, [], []),
      new("microsoft_services_subscriptions", "microsoft_store"));

  [Theory]
  [InlineData(false, "microsoft_store", "microsoft_services_subscriptions", "user-1")]
  [InlineData(true, "apple_app_store", "microsoft_services_subscriptions", "user-1")]
  [InlineData(true, "microsoft_store", "billing_portal", "user-1")]
  [InlineData(true, "microsoft_store", "https://example.test/", "user-1")]
  [InlineData(true, "microsoft_store", "microsoft_services_subscriptions", "user-2")]
  [InlineData(true, "microsoft_store", "microsoft_services_subscriptions", null)]
  public async Task SubscriptionManagementRequiresWindowsAndMatchingOwnershipAndDestination(
      bool windows, string provider, string destination, string? viewer)
  {
    var session = new ManagementSession { Current = new(viewer is null ? null : new User(viewer, "viewer")) };
    var service = new FakeSettingsService
    {
      MembershipOverviewResponse = MicrosoftOverview with { Management = new(destination, provider) },
    };
    using var model = new SettingsViewModel(service, sessionStore: session) { IsWindows = windows };
    await model.LoadAsync(TestContext.Current.CancellationToken);
    Assert.False(model.ShowsMicrosoftSubscriptions);
    Assert.Contains(model.MembershipLifecycleLines, line => line.Id == "management");
    await AssertNoManagementLaunch(model);
  }

  [Fact]
  public async Task FailedOrStaleSnapshotCannotLaunchAndAnOldFailureCannotReplaceFreshState()
  {
    var session = new ManagementSession();
    var service = new FakeSettingsService { MembershipOverviewResponse = MicrosoftOverview };
    using var model = new SettingsViewModel(service, sessionStore: session) { IsWindows = true };
    await model.LoadAsync(TestContext.Current.CancellationToken);
    model.OnUiLocaleChanged();
    Assert.DoesNotContain(model.MembershipLifecycleLines, line => line.Id == "management");
    Assert.All(model.MembershipPlanOptions, option => Assert.Equal(option.IsCurrentPlan, option.ShowPurchaseExplanation));
    var held = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
    var first = model.OpenMicrosoftSubscriptionsAsync(_ => held.Task);
    await AssertNoManagementLaunch(model);
    model.NoteMembershipOverviewStale();
    Assert.Contains(model.MembershipLifecycleLines, line => line.Id == "management");
    Assert.All(model.MembershipPlanOptions, option => Assert.True(option.ShowPurchaseExplanation));
    Assert.False(model.ShowsMicrosoftSubscriptions);
    await AssertNoManagementLaunch(model);
    await model.LoadAsync(TestContext.Current.CancellationToken);
    Assert.True(model.CanOpenMicrosoftSubscriptions);
    held.SetResult(false);
    await first;
    Assert.False(model.MicrosoftSubscriptionsFailed);
    service.VerificationRefresh = Task.FromException<MyIdentityResponse>(new HttpRequestException());
    await model.LoadAsync(TestContext.Current.CancellationToken);
    Assert.Contains(model.MembershipLifecycleLines, line => line.Id == "management");
    Assert.All(model.MembershipPlanOptions, option => Assert.True(option.ShowPurchaseExplanation));
    await AssertNoManagementLaunch(model);
    service.VerificationRefresh = null;
    await model.LoadAsync(TestContext.Current.CancellationToken);
    Assert.True(model.CanOpenMicrosoftSubscriptions);
    service.MembershipPlansFailure = new HttpRequestException();
    await model.LoadAsync(TestContext.Current.CancellationToken);
    Assert.Contains(model.MembershipLifecycleLines, line => line.Id == "management");
    Assert.All(model.MembershipPlanOptions, option => Assert.True(option.ShowPurchaseExplanation));
    Assert.False(model.ShowsMicrosoftSubscriptions);
    await AssertNoManagementLaunch(model);
  }

  [Fact]
  public async Task SessionEpochChangeDuringRefreshOrAfterLoadInvalidatesManagement()
  {
    var session = new ManagementSession();
    var service = new FakeSettingsService { MembershipOverviewResponse = MicrosoftOverview };
    using var model = new SettingsViewModel(service, sessionStore: session) { IsWindows = true };
    await model.LoadAsync(TestContext.Current.CancellationToken);
    var opened = new List<Uri>();
    await model.OpenMicrosoftSubscriptionsAsync(uri =>
    {
      opened.Add(uri);
      throw new InvalidOperationException("private browser exception");
    });
    Assert.Equal("https://account.microsoft.com/services", Assert.Single(opened).AbsoluteUri);
    Assert.True(model.MicrosoftSubscriptionsFailed);
    Assert.Null(model.ErrorMessage);
    session.Current = session.Current with { NativeSessionEpoch = 1 };
    await AssertNoManagementLaunch(model);
    model.RefreshMembershipOwner();
    Assert.Contains(model.MembershipLifecycleLines, line => line.Id == "management");
    Assert.All(model.MembershipPlanOptions, option => Assert.True(option.ShowPurchaseExplanation));
    Assert.False(model.MicrosoftSubscriptionsFailed);
    var identity = new TaskCompletionSource<MyIdentityResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
    service.VerificationRefresh = identity.Task;
    var loading = model.LoadAsync(TestContext.Current.CancellationToken);
    session.Current = session.Current with { NativeSessionEpoch = 2 };
    identity.SetResult(new(new User("user-1", "alice")));
    await loading;
    await AssertNoManagementLaunch(model);
    await model.LoadAsync(TestContext.Current.CancellationToken);
    await model.OpenMicrosoftSubscriptionsAsync(_ => Task.FromResult(true));
    Assert.False(model.MicrosoftSubscriptionsFailed);
    Assert.True(model.CanOpenMicrosoftSubscriptions);
    model.Dispose();
    await AssertNoManagementLaunch(model);
  }

  private static async Task AssertNoManagementLaunch(SettingsViewModel model)
  {
    var requests = new List<Uri>();
    Assert.False(model.CanOpenMicrosoftSubscriptions);
    await model.OpenMicrosoftSubscriptionsAsync(uri =>
    {
      requests.Add(uri);
      return Task.FromResult(true);
    });
    Assert.Empty(requests);
  }

  private sealed class ManagementSession : ISessionStore
  {
    public event EventHandler<SessionChangedEventArgs>? SessionChanged { add { } remove { } }
    public SessionSnapshot Current { get; set; } = new(new User("user-1", "alice"));
    public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task SignOutAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
  }
}
