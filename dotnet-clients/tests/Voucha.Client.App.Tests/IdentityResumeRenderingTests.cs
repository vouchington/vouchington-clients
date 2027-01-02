using System.Reflection;
using Voucha.Client.Core.Auth;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Settings;
using Xunit;

namespace Voucha.Client.App.Tests;

[Collection(MauiPageTestCollection.Name)]
public sealed class IdentityResumeRenderingTests
{
  private static void PrepareMaui()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    var application = new Application
    {
      Resources =
      {
        ["Headline"] = new Style(typeof(Label)),
        ["Body"] = new Style(typeof(Label)),
        ["Metadata"] = new Style(typeof(Label)),
      },
    };
    foreach (var key in UiMessageKey.All)
      application.Resources[key.Value] = UiLocalization.English.Localize(key);
  }

  [Fact]
  public async Task PendingIdentityShowsAnExplicitRetryableActionAndOnlyTheLocalizedError()
  {
    PrepareMaui();
    var service = DispatchProxy.Create<ISettingsService, VerificationProxy>();
    var proxy = (VerificationProxy)service;
    var session = new Session();
    using var model = new SettingsViewModel(service, sessionStore: session);
    await model.LoadAsync(TestContext.Current.CancellationToken);
    var opened = new List<Uri>();
    var page = new SettingsPage(model, session)
    {
      OpenExternalPage = uri =>
      {
        opened.Add(uri);
        return Task.FromResult(true);
      },
    };
    var button = page.FindByName<Button>("ResumeIdentityVerification");
    var section = Assert.IsType<VerticalStackLayout>(button.Parent);
    var failure = page.FindByName<Label>("IdentityVerificationFailure");
    Assert.False(section.IsVisible);
    proxy.Pending = true;
    await model.LoadAsync(TestContext.Current.CancellationToken);
    Assert.True(section.IsVisible);
    Assert.True(button.IsEnabled);
    Assert.Equal(UiLocalization.English.Localize(UiMessageKey.SettingsIdentityVerificationContinue), button.Text);
    Assert.False(failure.IsVisible);
    Assert.Equal(0, proxy.Requests);
    button.SendClicked();
    Assert.Equal(1, proxy.Requests);
    Assert.Empty(opened);
    Assert.True(failure.IsVisible);
    Assert.Equal(UiLocalization.English.Localize(UiMessageKey.SharedRequestErrorRetrieveVerification), failure.Text);
    Assert.DoesNotContain("private_session", model.ErrorMessage ?? "", StringComparison.Ordinal);
    button.SendClicked();
    Assert.Equal(new Uri("https://verify.stripe.com/vs_test"), Assert.Single(opened));
    Assert.False(failure.IsVisible);
    proxy.Pending = false;
    await model.LoadAsync(TestContext.Current.CancellationToken);
    Assert.False(section.IsVisible);
  }

  [Fact]
  public async Task ManageRequiresTheCurrentMicrosoftOverviewAndUsesTheExternalBrowser()
  {
    PrepareMaui();
    var service = DispatchProxy.Create<ISettingsService, VerificationProxy>();
    var proxy = (VerificationProxy)service;
    var session = new Session();
    using var model = new SettingsViewModel(service, sessionStore: session) { IsWindows = true };
    var opened = new List<Uri>();
    var page = new SettingsPage(model, session)
    {
      OpenExternalPage = uri =>
      {
        opened.Add(uri);
        return Task.FromResult(opened.Count > 1);
      },
    };
    var manage = page.FindByName<Button>("ManageMicrosoftSubscriptions");
    var failure = page.FindByName<Label>("MicrosoftSubscriptionsFailure");
    Assert.False(manage.IsVisible);
    proxy.Overview = new(null, [], new([], 0, [], []), new("microsoft_services_subscriptions", "microsoft_store"));
    await model.LoadAsync(TestContext.Current.CancellationToken);
    Assert.True(manage.IsVisible);
    Assert.True(manage.IsEnabled);
    Assert.Equal(UiLocalization.English.Localize(UiMessageKey.NativeSwiftCommonManage), manage.Text);
    Assert.Empty(opened);
    manage.SendClicked();
    Assert.Equal("https://account.microsoft.com/services", Assert.Single(opened).AbsoluteUri);
    Assert.True(failure.IsVisible);
    Assert.Equal(UiLocalization.English.Localize(UiMessageKey.NativeDotnetCsharpActionFailed), failure.Text);
    manage.SendClicked();
    Assert.Equal(2, opened.Count);
    Assert.False(failure.IsVisible);
    model.NoteMembershipOverviewStale();
    Assert.False(manage.IsVisible);
    Assert.False(manage.IsEnabled);
    manage.SendClicked();
    Assert.Equal(2, opened.Count);
    Assert.Equal(0, proxy.Requests);
  }

  public class VerificationProxy : SettingsCredentialsRenderedControlsTests.CredentialSettingsService
  {
    public NativeMembershipOverview? Overview { get; set; }
    public bool Pending { get; set; }
    public int Requests { get; private set; }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => targetMethod?.Name switch
    {
      nameof(ISettingsService.FetchMembershipOverviewAsync) => Task.FromResult(Overview),
      nameof(ISettingsService.FetchMyIdentityAsync) when Pending => Task.FromResult(new MyIdentityResponse(
          new User("user-1", "alice", VerificationStatus: "identity_pending"))),
      nameof(ISettingsService.ResumeIdentityVerificationAsync) => ++Requests == 1
          ? Task.FromException<IdentityVerificationSessionResponse>(new HttpRequestException("private_session"))
          : Task.FromResult(new IdentityVerificationSessionResponse(new Uri("https://verify.stripe.com/vs_test"))),
      _ => base.Invoke(targetMethod, args),
    };
  }

  private sealed class Session : ISessionStore
  {
    public event EventHandler<SessionChangedEventArgs>? SessionChanged
    {
      add { }
      remove { }
    }
    public SessionSnapshot Current { get; } = new(new User("user-1", "alice"));
    public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task SignOutAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
  }
}
