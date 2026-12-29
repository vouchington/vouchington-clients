using System.Reflection;
using System.Text.Json.Nodes;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App;
using Voucha.Client.App.Pages;
using Voucha.Client.Core;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Tests.Api;
using Voucha.Client.Core.Topics;
using Xunit;

namespace Voucha.Client.App.Tests;

[Collection(MauiPageTestCollection.Name)]
public sealed class PendingTopicClaimsPageTests
{
  [Theory]
  [InlineData("member", false)]
  [InlineData("moderator", true)]
  [InlineData("administrator", true)]
  public async Task OnlyStaffCanOpenAndContinueTheQueue(string role, bool allowed)
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    var app = new Application();
    foreach (var key in new[] { "Body", "Eyebrow", "Headline", "Metadata" })
      app.Resources[key] = new Style(typeof(Label));
    var locale = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    app.Resources["UiLocalizedValue"] = new UiLocalizedValueConverter(UiLocalization.English);
    app.Resources["UiLocaleVersion"] = new UiLocaleVersion(locale);
    var session = new Session();
    session.Current = new(new User("viewer", "member", Roles: [role]));
    var service = DispatchProxy.Create<ITopicsService, PublicEntityProvenanceRenderingTests.UnusedService>();
    using var topics = new TopicsViewModel(service);
    var payload = JsonNode.Parse(ApiFixtureLoader.LoadResponse("native.moderation.topic-claims.pending"))!;
    var first = payload.DeepClone();
    first["page_info"] = new JsonObject { ["end_cursor"] = "opaque+next", ["has_next_page"] = true };
    payload["claims"]![0]!["id"] = "second";
    payload["claims"]![0]!["topic_name"] = "Next topic";
    using var handler = new RecordingHandler([new(first.ToJsonString()), new(payload.ToJsonString())]);
    var config = new AppConfig(new Uri("https://api.test"));
    using var http = new HttpClient(handler) { BaseAddress = config.ApiBaseUrl };
    var page = new TopicsPage(topics, session, null!, service, null!, new VouchaApiClient(http),
        null!, null!, UiLocalization.English, locale, config);
    var navigation = new NavigationPage(page);
    var button = Assert.Single(VisualTreeElements.Descendants<Button>(page),
        item => item.AutomationId == "pending-topic-claims");
    Assert.Equal(allowed, button.IsVisible);
    button.SendClicked();
    if (!allowed)
    {
      Assert.Single(navigation.Navigation.NavigationStack);
      Assert.Empty(handler.Requests);
      return;
    }
    var queue = Assert.IsType<PendingTopicClaimsPage>(navigation.Navigation.NavigationStack.Last());
    await queue.LoadMoreAsync();
    Assert.Contains(VisualTreeElements.Descendants<Label>(queue), label => label.Text == "Public registry entry");
    Assert.Single(VisualTreeElements.Descendants<Button>(queue)).SendClicked();
    await PageTestWait.WaitUntilAsync(() => VisualTreeElements.Descendants<Label>(queue)
        .Any(label => label.Text == "Next topic"));
    Assert.Contains(VisualTreeElements.Descendants<Label>(queue), label => label.Text == "Example topic");
    Assert.Empty(VisualTreeElements.Descendants<Button>(queue));
    Assert.Contains("after=opaque%2Bnext", handler.Requests.Last().PathAndQuery);
    // A newer sign-in has already restored Current when the revocation arrives.
    queue.OnSessionChanged(session, new SessionChangedEventArgs(SessionSnapshot.Anonymous));
    Assert.Empty(VisualTreeElements.Descendants<Label>(queue));
  }

  [Theory]
  [InlineData(false, "Visible", "Visible")]
  [InlineData(false, null, "Unnamed user")]
  [InlineData(true, "Retained name", "Deleted user")]
  [InlineData(true, null, "Deleted user")]
  public async Task ClaimantLabelHonorsDeletionAndClearsOnSignOut(bool deleted, string? name, string expected)
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    _ = new Application();
    var session = new Session();
    var payload = JsonNode.Parse(ApiFixtureLoader.LoadResponse("native.moderation.topic-claims.pending"))!;
    var claim = payload["claims"]![0]!;
    claim["claimant_is_deleted"] = deleted;
    claim["claimant_display_name"] = name;
    claim["claimant_username"] = null;
    using var handler = new RecordingHandler(payload.ToJsonString());
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var page = new PendingTopicClaimsPage(new VouchaApiClient(http), session);
    await page.LoadMoreAsync();
    var labels = VisualTreeElements.Descendants<Label>(page).Select(label => label.Text).ToList();
    Assert.Contains(expected, labels);
    Assert.DoesNotContain("Retained name", labels);
    Assert.DoesNotContain(claim["claimant_user_id"]!.GetValue<string>(), labels);
    session.Current = SessionSnapshot.Anonymous;
    page.OnSessionChanged(session, new SessionChangedEventArgs(session.Current));
    await page.LoadMoreAsync();
    Assert.Empty(VisualTreeElements.Descendants<Label>(page));
    Assert.Empty(VisualTreeElements.Descendants<Button>(page));
    Assert.Single(handler.Requests);
  }

  private sealed class Session : ISessionStore
  {
    public event EventHandler<SessionChangedEventArgs>? SessionChanged { add { } remove { } }
    public SessionSnapshot Current { get; set; } = new(new User("viewer", "staff", Roles: ["administrator"]));
    public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task SignOutAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
  }
}
