using System.Net;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Api;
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

  private sealed class TimeoutHandler : HttpMessageHandler
  {
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        Task.FromException<HttpResponseMessage>(new TaskCanceledException("private", new TimeoutException()));
  }

  private sealed class HostPage : ContentPage, IDeliveryReportHost
  {
    public DeliveryReports Reports { get; } = new(new ConfirmationSessionStore());
    public IServiceProvider? Services => null;
  }
}
