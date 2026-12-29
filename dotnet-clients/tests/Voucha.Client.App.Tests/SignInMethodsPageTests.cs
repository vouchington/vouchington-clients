using System.Net;
using System.Text.Json;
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

  [Theory]
  [InlineData(false, true)]
  [InlineData(true, false)]
  [InlineData(true, true)]
  public async Task OnlySupportedPasskeySettingsOfferRegistration(bool passkeys, bool supported)
  {
    AccountTypeAuthorRenderingTests.InstallPageResources();
    using var http = Client("native.auth.passkeys.registration.options");
    string? marker = null;
    var recovery = new PasskeyRegistrationRecovery(_ => marker, (_, value) => marker = value);
    using var model = new SignInMethodsViewModel(new VouchaApiClient(http, new Confirmation()), new Sessions(), passkeys, recovery);
    var calls = 0;
    Task<JsonElement> Register(PasskeyRegistrationOptions options, CancellationToken token)
    {
      token.ThrowIfCancellationRequested();
      Assert.Equal("voucha.ai", options.Rp.Id);
      calls++;
      var fixture = ApiFixtureLoader.ManifestFixtures.Single(item => item.Id == "native.auth.passkeys.registration.verify");
      return Task.FromResult(fixture.RequestBody!.Value.GetProperty("response"));
    }
    var page = new SignInMethodsPage(model, supported ? Register : null);
    var setup = page.FindByName<VerticalStackLayout>("PasskeySetup");
    Assert.Equal(passkeys && supported, setup.IsVisible);
    if (!setup.IsVisible) return;

    var input = Assert.Single(setup.Children.OfType<Entry>());
    input.Text = "Device";
    Assert.Equal("Device", model.Name);
    ((IButtonController)Assert.Single(setup.Children.OfType<Button>())).SendClicked();
    await Task.Yield();
    Assert.Equal(1, calls);
    Assert.Equal("Device", Assert.Single(model.Methods).Name);
    Assert.Equal(string.Empty, input.Text);
    Assert.Equal(UiMessageKey.ExtractedMyPasskeyManagerPasskeyAddedSuccessfully6cfc7389, model.Status);
  }

  [Fact]
  public async Task VerificationLimitShowsBothAccountAndDeviceGuidanceAfterRefresh()
  {
    AccountTypeAuthorRenderingTests.InstallPageResources();
    using var handler = new RecordingHandler([
        new RecordedResponse(ApiFixtureLoader.LoadResponse("native.auth.passkeys.registration.options")),
        new RecordedResponse("""{"code":"PASSKEY_LIMIT_REACHED","message":"Limit"}""", HttpStatusCode.Conflict),
        new RecordedResponse(ApiFixtureLoader.LoadResponse("native.auth.passkeys.list")),
    ]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    string? marker = null;
    var recovery = new PasskeyRegistrationRecovery(_ => marker, (_, value) => marker = value);
    using var model = new SignInMethodsViewModel(new VouchaApiClient(http, new Confirmation()), new Sessions(), true, recovery);
    var page = new SignInMethodsPage(model);
    var limit = UiMessageKey.SettingsPasskeyLimit;
    var refused = UiMessageKey.SettingsPasskeyRegistrationRefused;
    page.Resources[limit.Value] = UiLocalization.English.Localize(limit);
    page.Resources[refused.Value] = UiLocalization.English.Localize(refused);
    await model.AddPasskeyAsync((_, _) => Task.FromResult(JsonSerializer.SerializeToElement(new { id = "new" })));
    Assert.Equal(3, handler.Requests.Count);
    Assert.Single(model.Methods);
    var labels = VisualTreeElements.Descendants<Label>(page).Where(label => label.IsVisible).Select(label => label.Text).ToList();
    Assert.Contains(UiLocalization.English.Localize(limit), labels);
    Assert.Contains(UiLocalization.English.Localize(refused), labels);
    model.Dispose();
    Assert.False(model.ShowPasskeyLimit);
  }

  [Fact]
  public async Task PendingRegistrationDisablesSetupUntilReviewAndShowsGuidance()
  {
    AccountTypeAuthorRenderingTests.InstallPageResources();
    using var http = Client("native.auth.passkeys.list");
    string? marker = Guid.NewGuid().ToString("N");
    var recovery = new PasskeyRegistrationRecovery(_ => marker, (_, value) => marker = value);
    using var model = new SignInMethodsViewModel(new VouchaApiClient(http), new Sessions(), true, recovery);
    var page = new SignInMethodsPage(model, (_, _) => throw new Xunit.Sdk.XunitException("Unexpected registration"));
    var key = UiMessageKey.SettingsPasskeyRegistrationUnknown;
    page.Resources[key.Value] = UiLocalization.English.Localize(key);
    var setup = page.FindByName<VerticalStackLayout>("PasskeySetup");
    Assert.False(setup.IsEnabled);
    await model.LoadMoreAsync();
    Assert.True(setup.IsEnabled);
    Assert.Equal(UiLocalization.English.Localize(key), page.FindByName<Label>("Status").Text);
    Assert.Contains(VisualTreeElements.Descendants<Label>(page), label => label.Text == "Device");
  }

  private static HttpClient Client(string fixture) =>
      new(new Handler(fixture)) { BaseAddress = new Uri("https://example.test") };

  private sealed class Handler(string fixture) : HttpMessageHandler
  {
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      var denied = request.Method == HttpMethod.Delete;
      var body = request.RequestUri?.AbsolutePath == "/api/v1/auth/passkeys/registration/verify"
          ? "native.auth.passkeys.registration.verify"
          : fixture;
      return Task.FromResult(new HttpResponseMessage(denied ? HttpStatusCode.Forbidden : HttpStatusCode.OK)
      {
        Content = new StringContent(ApiFixtureLoader.LoadResponse(denied ? "native.auth.totp.remove.staff" : body)),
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
