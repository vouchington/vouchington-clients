using System.Net;
using System.Text.Json;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.App.Tests;

[Collection(MauiPageTestCollection.Name)]
public sealed class PasskeyMfaRenderedTests
{
  [Fact]
  public async Task RenderedActionAllowsCancellationAndRetryThenShowsExpiry()
  {
    PrepareMaui();
    var options = new RecordedResponse(ApiFixtureLoader.LoadResponse("native.auth.mfa.passkeys.options"));
    using var handler = new RecordingHandler([
        options, options, new(ApiFixtureLoader.LoadResponse("native.auth.mfa.passkeys.rejected"), HttpStatusCode.Unauthorized),
        options, new(ApiFixtureLoader.LoadResponse("native.auth.mfa.passkeys.expired"), HttpStatusCode.Unauthorized),
    ]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://voucha.ai") };
    var store = new AnonymousSessionStore();
    using var model = new AuthViewModel(
        new AuthenticationService(new VouchaApiClient(http), store, new Provider(true)), store);
    var page = new AuthPage(model);
    model.AcceptMfaChallenge("attempt");
    var button = Assert.Single(VisualTreeElements.Descendants<Button>(page), item => item.AutomationId == "auth-passkey");
    Assert.True(button.IsVisible);
    Assert.Equal(UiLocalization.English.Localize(UiMessageKey.NativeDotnetAuthSignInWithPasskey), button.Text);
    await TapAsync(button, model);
    Assert.Null(model.StatusMessage);
    Assert.Single(handler.Requests);
    await TapAsync(button, model);
    var retry = UiLocalization.English.Localize(UiMessageKey.ExtractedAuthMfaStepUnableToVerifyPleaseTryAgainB7979b96);
    Assert.Contains(VisualTreeElements.Descendants<Label>(page), label => label.Text == retry);
    await TapAsync(button, model);
    var expired = UiLocalization.English.Localize(UiMessageKey.SharedLoginAttemptExpired);
    Assert.Contains(VisualTreeElements.Descendants<Label>(page), label => label.Text == expired);
    Assert.Equal(5, handler.Requests.Count);
    Assert.False(model.IsAuthenticated);
  }

  [Fact]
  public async Task AuthenticatorCodeShowsTheDeadlineThenGenericGuidanceOnTheNextRefusal()
  {
    PrepareMaui();
    using var handler = new CodeCooldown();
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://voucha.ai") };
    var store = new AnonymousSessionStore();
    using var model = new AuthViewModel(
        new AuthenticationService(new VouchaApiClient(http), store, new Provider(false)), store, timeProvider: new Clock());
    var page = new AuthPage(model);
    model.AcceptMfaChallenge("attempt");
    model.TotpCode = "123456";
    var button = Assert.Single(VisualTreeElements.Descendants<Button>(page),
        item => item.Text == UiLocalization.English.Localize(UiMessageKey.NativeDotnetAuthVerifyMfa));
    await TapAsync(button, model);
    var guidance = UiLocalization.English.Localize(UiMessageKey.SharedRateLimitRetryLater);
    var deadline = DateTimeOffset.UnixEpoch.AddSeconds(75).ToString("G", UiLocalization.English.Culture);
    Assert.Contains(VisualTreeElements.Descendants<Label>(page), label => label.Text == guidance + " " + deadline);
    Assert.Equal("123456", model.TotpCode);
    await TapAsync(button, model);
    Assert.Contains(VisualTreeElements.Descendants<Label>(page), label => label.Text == guidance);
    Assert.Equal(2, handler.Count);
  }

  private sealed class Clock : TimeProvider
  {
    public override DateTimeOffset GetUtcNow() => DateTimeOffset.UnixEpoch;
    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
  }

  private sealed class CodeCooldown : HttpMessageHandler
  {
    public int Count { get; private set; }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
      if (++Count == 1) response.Headers.RetryAfter = new(TimeSpan.FromSeconds(75));
      return Task.FromResult(response);
    }
  }

  [Fact]
  public void UnsupportedDeviceKeepsTheCodeActionWithoutOfferingAnotherFirstFactor()
  {
    PrepareMaui();
    using var http = new HttpClient(new RecordingHandler("{}")) { BaseAddress = new Uri("https://voucha.ai") };
    var store = new AnonymousSessionStore();
    using var model = new AuthViewModel(
        new AuthenticationService(new VouchaApiClient(http), store, new Provider(false)), store);
    var page = new AuthPage(model);
    var button = Assert.Single(VisualTreeElements.Descendants<Button>(page), item => item.AutomationId == "auth-passkey");
    Assert.True(button.IsVisible);
    model.AcceptMfaChallenge("attempt");
    Assert.False(button.IsVisible);
    Assert.Contains(VisualTreeElements.Descendants<Button>(page), item => item.IsVisible &&
        item.Text == UiLocalization.English.Localize(UiMessageKey.NativeDotnetAuthVerifyMfa));
    model.ClearMfaChallenge();
    Assert.True(button.IsVisible);
  }

  private static async Task TapAsync(Button button, AuthViewModel model)
  {
    var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    model.PropertyChanged += (_, args) =>
    {
      if (args.PropertyName == nameof(model.IsLoading) && !model.IsLoading) finished.TrySetResult();
    };
    ((IButtonController)button).SendClicked();
    await finished.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
  }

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

  private sealed class Provider(bool supported) : IPasskeyAssertionProvider
  {
    private bool first = true;
    public bool SupportsMfa => supported;

    public Task<PasskeyAssertionResponse> GetAssertionAsync(
        PasskeyAuthenticationOptions options, CancellationToken cancellationToken = default)
    {
      if (first)
      {
        first = false;
        throw new OperationCanceledException(cancellationToken);
      }
      return Task.FromResult(ApiFixtureLoader.ManifestFixtures.Single(item => item.Id == "native.auth.mfa.passkeys.verified")
          .RequestBody!.Value.GetProperty("response").Deserialize<PasskeyAssertionResponse>(VouchaApiJson.Options)!);
    }
  }
}
