using System.Net;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Content;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Tests.Api;
using Voucha.Client.Core.Tests.Support;
using Xunit;

namespace Voucha.Client.App.Tests;

[Collection(MauiPageTestCollection.Name)]
public sealed class DeliveryReportButtonTests
{
  [Fact]
  public async Task MountedButtonFollowsLocaleBeforeAndAfterSubmission()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    _ = new Application();
    using var locale = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    var localization = new UiLocalization(locale);
    using var scope = UiCopy.PushLocalization(localization);
    var page = new HostPage();
    var initial = UiMessageKey.NativeDotnetCsharpDialogsReport;
    var submitted = UiMessageKey.NativeSwiftModerationReportsReportSubmitted;
    void ChangeLocale(string language)
    {
      locale.ApplySavedLocale(language);
      foreach (var key in new[] { initial, submitted }) page.Resources[key.Value] = localization.Localize(key);
    }

    ChangeLocale("en");
    var target = new ReportableNote("first", "sender", "preview");
    var button = new DeliveryReportButton { Host = page, Target = target };
    page.Content = button;
    Assert.Equal("Report", button.Text);
    ChangeLocale("es");
    Assert.NotEqual("Report", button.Text);
    Assert.Equal(localization.Localize(initial), button.Text);

    using var http = new HttpClient(new RecordingHandler("", HttpStatusCode.NoContent)) { BaseAddress = new("https://api.test") };
    Assert.True(await page.Reports.For(target)!.SubmitAsync(
        new VouchaApiClient(http), "spam", null, "proof", TestContext.Current.CancellationToken));
    Assert.False(button.IsEnabled);
    Assert.Equal(localization.Localize(submitted), button.Text);
    Assert.NotEqual("Report submitted", button.Text);
    ChangeLocale("en");
    Assert.Equal("Report submitted", button.Text);
  }

  [Fact]
  public async Task TimedOutSubmissionReturnsARetryPromptWithoutServerDetails()
  {
    var action = new DeliveryReports(new ConfirmationSessionStore()).For(new("delivery", "sender", "note"))!;
    using var http = new HttpClient(new TimeoutHandler()) { BaseAddress = new("https://api.test") };
    var result = await DeliveryReportButton.SubmitAsync(action, new VouchaApiClient(http), "spam", null, "proof");
    var retry = Assert.IsType<NativeReportSubmissionResult.Failed>(result);
    Assert.Equal(UiLocalization.English.Localize(UiMessageKey.ExtractedAuthLoginFormUnableToConnectPleaseTryAgainA2f03233),
        UiLocalization.English.Resolve(retry.Message));
    Assert.True(action.CanSubmit);
  }

  [Fact]
  public async Task DomainReportTimeoutOffersRetryButCancellationStaysSilent()
  {
    using var scope = UiCopy.PushLocalization(UiLocalization.English);
    var result = await NativeReportPrompt.SubmitAsync(
        () => throw new TaskCanceledException("private", new TimeoutException()), delivery: false);
    var failure = Assert.IsType<NativeReportSubmissionResult.Failed>(result);
    Assert.Equal("Unable to connect. Please try again.", NativeReportPrompt.RetryMessage(failure.Message, failure.RetryAt));
    Assert.Null(await NativeReportPrompt.SubmitAsync(() => throw new OperationCanceledException(), delivery: false));
  }

  [Fact]
  public async Task ReportRetryPromptIncludesTheLocalizedDeadline()
  {
    using var scope = UiCopy.PushLocalization(UiLocalization.English);
    var action = new DeliveryReports(new ConfirmationSessionStore()).For(new("delivery", "sender", "preview"))!;
    using var http = new HttpClient(new ThrottledHandler()) { BaseAddress = new("https://api.test") };
    var result = await DeliveryReportButton.SubmitAsync(action, new VouchaApiClient(http), "spam", null, "proof");
    var retry = Assert.IsType<NativeReportSubmissionResult.Failed>(result);
    var deadline = Assert.IsType<DateTimeOffset>(retry.RetryAt);
    Assert.Equal("Too many requests. Please try again later. " + deadline.ToString("G", UiCopy.CurrentLocalization.Culture),
        NativeReportPrompt.RetryMessage(retry.Message, retry.RetryAt));
  }

  private sealed class ThrottledHandler : HttpMessageHandler
  {
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
      response.Headers.RetryAfter = new(TimeSpan.FromSeconds(91));
      return Task.FromResult(response);
    }
  }

  private sealed class TimeoutHandler : HttpMessageHandler
  {
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        Task.FromException<HttpResponseMessage>(new TaskCanceledException("private", new TimeoutException()));
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task MountedButtonFollowsSameMemberMfaAndKeepsItsOriginalAccount(bool initiallyBlocked)
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    _ = new Application();
    var session = new EligibilitySession();
    session.Publish("viewer", initiallyBlocked);
    var page = new HostPage(session);
    var target = new ReportableNote("first", "sender", "preview");
    var button = new DeliveryReportButton { Host = page, Target = target };
    page.Content = button;
    button.SetAttached(true);
    Assert.Equal(!initiallyBlocked, button.IsVisible);
    session.Publish("viewer", false);
    var original = Assert.IsType<DeliveryReport>(page.Reports.For(target));
    Assert.True(button.IsVisible);
    Assert.True(button.IsEnabled);

    session.Publish("viewer", true);
    Assert.False(button.IsVisible);
    Assert.False(button.IsEnabled);
    Assert.Null(page.Reports.For(target));
    using var handler = new RecordingHandler("", HttpStatusCode.NoContent);
    using var http = new HttpClient(handler) { BaseAddress = new("https://api.test") };
    Assert.False(await original.SubmitAsync(new VouchaApiClient(http), "spam", null, "proof", TestContext.Current.CancellationToken));
    Assert.Empty(handler.Requests);

    session.Publish("viewer", false);
    Assert.True(button.IsVisible);
    Assert.Same(original, page.Reports.For(target));
    button.Target = null;
    Assert.False(session.HasListeners);
    button.Target = target;
    Assert.True(session.HasListeners);
    button.SetAttached(false);
    Assert.False(session.HasListeners);
    session.Publish("viewer", true);
    button.SetAttached(true);
    Assert.False(button.IsVisible);
    session.Publish("viewer", false);
    Assert.True(button.IsVisible);
    session.Publish("another", false);
    Assert.False(button.IsVisible);
    button.SetAttached(false);
  }

  private sealed class EligibilitySession : ISessionStore
  {
    public event EventHandler<SessionChangedEventArgs>? SessionChanged;
    public bool HasListeners => SessionChanged is not null;
    public SessionSnapshot Current { get; private set; } = SessionSnapshot.Anonymous;
    public void Publish(string id, bool blocked)
    {
      Current = new(new User(id, id, StaffMfaRequired: blocked));
      SessionChanged?.Invoke(this, new SessionChangedEventArgs(Current));
    }

    public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task SignOutAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
  }

  private sealed class HostPage(ISessionStore? session = null) : ContentPage, IDeliveryReportHost
  {
    public DeliveryReports Reports { get; } = new(session ?? new ConfirmationSessionStore());
    public IServiceProvider? Services => null;
  }
}
