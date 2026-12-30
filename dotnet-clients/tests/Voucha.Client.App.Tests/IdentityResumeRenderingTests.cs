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
      OpenVerificationPage = uri =>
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

  public class VerificationProxy : SettingsCredentialsRenderedControlsTests.CredentialSettingsService
  {
    public bool Pending { get; set; }
    public int Requests { get; private set; }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => targetMethod?.Name switch
    {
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
