using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Moderation;
using Voucha.Client.Core.Navigation;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.App.Tests;

[Collection(MauiPageTestCollection.Name)]
public sealed class EmbeddingCalibrationPageTests
{
  [Fact]
  public async Task AdminOpensCalibrationSelectsAFieldAndLabelsAPair()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    Application.Current ??= new Application();
    using var handler = new RecordingHandler(new[] { "report", "report", "sample", "label", "apply" }
        .Select(name => new RecordedResponse(ApiFixtureLoader.LoadResponse($"native.calibration.{name}"))));
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var provider = new MutableNavigationViewerProvider();
    provider.SetViewer(new NavigationViewer(true, ["administrator"], IdentityId: "admin"));
    var client = new VouchaApiClient(http);
    using var staff = new ModerationAppealsViewModel(new ModerationModalAppealsService(), provider.CurrentViewer,
        viewerProvider: provider, classifierService: new ApiModerationService(client),
        calibrationClient: client, sessionStore: new AdminSession());
    using var reports = new ModerationAppealsPage(staff);
    var navigation = new NavigationPage(reports);
    ButtonOn(reports, "admin-calibration").SendClicked();
    Assert.IsType<EmbeddingCalibrationPage>(navigation.Navigation.NavigationStack.Last());
    var model = Assert.IsType<EmbeddingCalibrationViewModel>(staff.Calibration);
    var confirmed = false;
    var page = new EmbeddingCalibrationPage(model, message =>
    {
      confirmed = message == $"{UiCopy.Localize(UiMessageKey.EvalsCalibrationTopicSearch)} · 0.1251";
      return Task.FromResult(confirmed);
    });
    await page.ActivateAsync();
    var fields = Assert.Single(VisualTreeElements.Descendants<Picker>(page), picker => picker.AutomationId == "calibration-fields");
    Assert.Equal(5, fields.ItemsSource.Count);
    fields.SelectedIndex = 1;
    Assert.EndsWith("field=topic_distance", handler.PathAndQuery, StringComparison.Ordinal);
    ButtonOn(page, "calibration-sample").SendClicked();
    Assert.Contains(VisualTreeElements.Descendants<Label>(page), label => label.Text == "Train travel");
    Assert.Contains(VisualTreeElements.Descendants<Label>(page), label => label.Text == "Travel by train");
    var save = ButtonOn(page, "calibration-apply");
    Assert.False(save.IsVisible);
    ButtonOn(page, "calibration-00000000-0000-7000-8000-000000000941-Same").SendClicked();
    Assert.Contains(VisualTreeElements.Descendants<Label>(page),
        label => label.Text?.Contains("Precision and recall describe this sample only.", StringComparison.Ordinal) == true);
    Assert.True(save.IsVisible);
    save.SendClicked();
    Assert.True(confirmed);
    Assert.Equal("/api/v1/embedding-calibration/applied-thresholds", handler.PathAndQuery);
    Assert.Contains(VisualTreeElements.Descendants<Label>(page), label => label.Text == "Threshold applied.");
    Assert.False(save.IsVisible);
    provider.SetViewer(new NavigationViewer(true, ["moderator"], IdentityId: "admin"));
    Assert.False(ButtonOn(reports, "admin-calibration").IsVisible);
    Assert.Null(model.Report);
    Assert.False(fields.IsEnabled);
    Assert.DoesNotContain(VisualTreeElements.Descendants<Label>(page), label => label.Text == "Train travel");
  }

  [Fact]
  public async Task SummaryAndConfirmationUseTheSavedLocaleOnAnEnglishDevice()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    var app = new Application();
    using var locale = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    locale.ApplySavedLocale("fr");
    using var version = new UiLocaleVersion(locale);
    app.Resources["UiLocaleVersion"] = version;
    var copy = new UiLocalization(locale);
    using var scope = UiCopy.PushLocalization(copy);
    using var handler = new RecordingHandler([new RecordedResponse(ApiFixtureLoader.LoadResponse("native.calibration.label"))]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var provider = new MutableNavigationViewerProvider();
    provider.SetViewer(new NavigationViewer(true, ["administrator"], IdentityId: "admin"));
    var client = new VouchaApiClient(http);
    using var staff = new ModerationAppealsViewModel(new ModerationModalAppealsService(), provider.CurrentViewer,
        viewerProvider: provider, classifierService: new ApiModerationService(client),
        calibrationClient: client, sessionStore: new AdminSession());
    var model = Assert.IsType<EmbeddingCalibrationViewModel>(staff.Calibration);
    string? confirmation = null;
    var page = new EmbeddingCalibrationPage(model, message =>
    {
      confirmation = message;
      return Task.FromResult(false);
    });
    await page.ActivateAsync();

    var summary = Assert.Single(VisualTreeElements.Descendants<Label>(page), label => label.AutomationId == "calibration-summary");
    Assert.Contains("0,75", summary.Text, StringComparison.Ordinal);
    Assert.Contains("0,1251", summary.Text, StringComparison.Ordinal);
    Assert.Contains(copy.FormatPercent((decimal)model.Report!.Floor), summary.Text, StringComparison.Ordinal);
    Assert.Contains(copy.FormatPercent((decimal)model.Report.Suggestion!.Precision!.Rate), summary.Text, StringComparison.Ordinal);
    ButtonOn(page, "calibration-apply").SendClicked();
    Assert.Equal($"{copy.Localize(UiMessageKey.EvalsStoryClustering)} · 0,1251", confirmation);
    var fields = Assert.Single(VisualTreeElements.Descendants<Picker>(page), picker => picker.AutomationId == "calibration-fields");
    var pairs = Assert.Single(VisualTreeElements.Descendants<Picker>(page), picker => picker.AutomationId == "calibration-pairs");
    var field = fields.SelectedIndex;
    var pair = pairs.SelectedIndex;
    locale.ApplySavedLocale("en");
    Assert.Equal("Story clustering", fields.ItemsSource[field]);
    Assert.Contains("0.1251", summary.Text, StringComparison.Ordinal);
    Assert.Equal(field, fields.SelectedIndex);
    Assert.Equal(pair, pairs.SelectedIndex);
    Assert.Single(handler.Requests);
  }

  [Fact]
  public async Task SampleRefusalIsVisibleAndReloadClearsTheExplanation()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    Application.Current ??= new Application();
    using var scope = UiCopy.PushLocalization(UiLocalization.English);
    var report = new RecordedResponse(ApiFixtureLoader.LoadResponse("native.calibration.report"));
    using var handler = new RecordingHandler([
        report, new("""{"message":"Calibration sample changed. Please retry."}""", System.Net.HttpStatusCode.Conflict),
        report, new("""{"message":"private diagnostic"}""", System.Net.HttpStatusCode.InternalServerError),
    ]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var client = new VouchaApiClient(http);
    using var staff = new ModerationAppealsViewModel(new ModerationModalAppealsService(),
        new NavigationViewer(true, ["administrator"], IdentityId: "admin"),
        classifierService: new ApiModerationService(client), calibrationClient: client, sessionStore: new AdminSession());
    var page = new EmbeddingCalibrationPage(staff.Calibration!);
    await page.ActivateAsync();
    var status = Assert.Single(VisualTreeElements.Descendants<Label>(page), label => label.AutomationId == "calibration-status");
    ButtonOn(page, "calibration-sample").SendClicked();
    Assert.Equal("Calibration sample changed. Please retry.", status.Text);
    Assert.False(ButtonOn(page, "calibration-apply").IsVisible);
    ButtonOn(page, "calibration-refresh").SendClicked();
    Assert.True(string.IsNullOrEmpty(status.Text));
    ButtonOn(page, "calibration-sample").SendClicked();
    Assert.Equal(UiCopy.Localize(UiMessageKey.NativeDotnetCsharpActionFailed), status.Text);
    Assert.Equal(4, handler.Requests.Count);
  }

  private static Button ButtonOn(ContentPage page, string id) =>
      Assert.Single(VisualTreeElements.Descendants<Button>(page), button => button.AutomationId == id);

  private sealed class AdminSession : ISessionStore
  {
    public SessionSnapshot Current { get; } = new(new User("admin", "administrator", Roles: ["administrator"]));
    public event EventHandler<SessionChangedEventArgs>? SessionChanged { add { } remove { } }
    public Task SignOutAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
  }
}
