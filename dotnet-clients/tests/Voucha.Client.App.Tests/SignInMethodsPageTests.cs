using System.Net;
using Microsoft.Maui.Controls;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Settings;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.App.Tests;

[Collection(MauiPageTestCollection.Name)]
public sealed class SignInMethodsPageTests
{
  [Fact]
  public async Task AuthenticatorSetupShowsManualKeyAndWipesItOnDismissal()
  {
    AccountTypeAuthorRenderingTests.InstallPageResources();
    using var http = Client("native.auth.totp.setup");
    using var model = new SignInMethodsViewModel(new VouchaApiClient(http, new Confirmation()), new Sessions(), false);
    var page = new SignInMethodsPage(model);
    var title = UiMessageKey.ExtractedTotpManagerAuthenticatorListConfirmEebdd24a;
    page.Resources[title.Value] = UiLocalization.English.Localize(title);
    await model.StartSetupAsync();
    var secret = model.Secret;
    Assert.False(string.IsNullOrEmpty(secret));
    var key = Assert.Single(VisualTreeElements.Descendants<Label>(page), label => label.Text == secret);
    var code = Assert.Single(VisualTreeElements.Descendants<Entry>(page), entry => entry.IsPassword);
    var fields = Assert.IsType<VerticalStackLayout>(code.Parent);
    Assert.False(fields.IsVisible);
    var confirm = Assert.Single(VisualTreeElements.Descendants<Button>(page),
        button => button.Text == UiLocalization.English.Localize(title));
    Assert.True(confirm.IsVisible);
    ((IButtonController)confirm).SendClicked();
    Assert.False(confirm.IsVisible);
    Assert.True(fields.IsVisible);
    code.Text = "123456";
    Assert.Equal(code.Text, model.Code);
    model.Dispose();
    Assert.True(string.IsNullOrEmpty(key.Text));
    Assert.True(string.IsNullOrEmpty(code.Text));
  }

  [Fact]
  public async Task PasskeyListRendersDeviceNameAndStaffRefusal()
  {
    AccountTypeAuthorRenderingTests.InstallPageResources();
    var status = UiMessageKey.SharedSignInMethodRemovalStaffMfa;
    using var http = Client("native.auth.passkeys.list");
    using var model = new SignInMethodsViewModel(new VouchaApiClient(http, new Confirmation()), new Sessions(), true);
    var page = new SignInMethodsPage(model);
    page.Resources[status.Value] = UiLocalization.English.Localize(status);
    await model.LoadMoreAsync();
    Assert.Contains(VisualTreeElements.Descendants<Label>(page), label => label.Text == "Device");
    var created = UiCopy.FormatDateTime(Assert.Single(model.Methods).CreatedAt);
    Assert.Contains(VisualTreeElements.Descendants<Label>(page), label => label.Text == created);
    var remove = Assert.Single(VisualTreeElements.Descendants<Button>(page),
        button => button.CommandParameter is SignInMethod);
    await model.RemoveAsync(Assert.IsType<SignInMethod>(remove.CommandParameter));
    Assert.Equal(status, model.Status);
    Assert.Contains(UiLocalization.English.Localize(status), VisualTreeElements.Descendants<Label>(page).Select(label => label.Text));
  }

  private static HttpClient Client(string fixture) =>
      new(new Handler(fixture)) { BaseAddress = new Uri("https://example.test") };

  private sealed class Handler(string fixture) : HttpMessageHandler
  {
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      var denied = request.Method == HttpMethod.Delete;
      return Task.FromResult(new HttpResponseMessage(denied ? HttpStatusCode.Forbidden : HttpStatusCode.OK)
      {
        Content = new StringContent(ApiFixtureLoader.LoadResponse(denied ? "native.auth.totp.remove.staff" : fixture)),
      });
    }
  }

  private sealed class Confirmation : IAccountChangeConfirmation
  {
    public Func<bool> PinSession() => () => true;
    public Task<AccountChangeProof> ConfirmAsync(UiMessageKey? description, CancellationToken cancellationToken) =>
        Task.FromResult(new AccountChangeProof("fixture-proof", () => true));
  }

  private sealed class Sessions : ISessionStore
  {
    public event EventHandler<SessionChangedEventArgs>? SessionChanged { add { } remove { } }
    public SessionSnapshot Current { get; } = new(new User("user", "member"));
    public Task RefreshAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    public Task SignOutAsync(CancellationToken cancellationToken) => Task.CompletedTask;
  }
}
