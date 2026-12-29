using System.Net;
using System.Reflection;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Graphics;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Notifications;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.App.Tests;

[Collection(MauiPageTestCollection.Name)]
public sealed class ClaimDecisionTests
{
  [Theory]
  [InlineData("verified", "Your topic claim was verified")]
  [InlineData("rejected", "Your topic claim was rejected")]
  [InlineData("revoked", "Your topic claim was revoked")]
  public async Task OpenDecisionFromInbox(string state, string title)
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    var app = new Application();
    foreach (var key in new[] { "Body", "Eyebrow", "Headline", "Metadata" }) app.Resources[key] = new Style(typeof(Label));
    app.Resources["UiLocalizedValue"] = new UiLocalizedValueConverter(UiLocalization.English);
    app.Resources["UiLocaleVersion"] = new UiLocaleVersion(new UiLocaleController(new StubDeviceLanguageProvider("en")));
    app.Resources["AccentColor"] = Colors.Blue;
    foreach (var key in UiMessageKey.All) app.Resources[key.Value] = UiLocalization.English.Localize(key);
    var json = JsonNode.Parse(ApiFixtureLoader.LoadResponse("native.topic-claims.page"))!;
    var claim = json["results"]![0]!;
    claim["state"] = state;
    if (state == "rejected") claim["topic_id"] = "00000000-0000-7000-8000-000000000302";
    claim["rejection_reason"] = "Missing evidence";
    claim["revocation_reason"] = "Role ended";
    using var handler = new RecordingHandler([
        new(ApiFixtureLoader.LoadResponse("native.notifications.topic-claims")),
        new("", HttpStatusCode.NoContent), new(json.ToJsonString())]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var client = new VouchaApiClient(http);
    using var model = new NotificationsViewModel(new ApiNotificationsService(client));
    var session = new Session();
    var inbox = new NotificationsPage(model, new AppShell(), client, session, NullLogger<NotificationsPage>.Instance);
    var navigation = new NavigationPage(inbox);
    await model.LoadAsync(TestContext.Current.CancellationToken);
    var item = Assert.Single(model.Items, row => row.Kind == "topic_claim_" + state);
    Assert.Null(ClaimDecisionPage.ForNotification(item with { EventKey = "other" }, item.TargetPath, client, session));
    var list = Assert.Single(VisualTreeElements.Descendants<CollectionView>(inbox));
    var card = Assert.IsType<Border>(list.ItemTemplate.CreateContent());
    card.BindingContext = item;
    var tap = Assert.Single(card.GestureRecognizers.OfType<TapGestureRecognizer>());
    var send = typeof(TapGestureRecognizer).GetMethod("SendTapped", BindingFlags.Instance | BindingFlags.NonPublic);
    Assert.NotNull(send);
    var pushed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    navigation.ChildAdded += (_, args) =>
    {
      if (args.Element is ClaimDecisionPage) pushed.TrySetResult();
    };
    send.Invoke(tap, [card, null]);
    if (navigation.Navigation.NavigationStack.Last() is not ClaimDecisionPage)
      await pushed.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
    var page = Assert.IsType<ClaimDecisionPage>(navigation.Navigation.NavigationStack.Last());
    Assert.Equal(title, page.Title);
    await page.LoadAsync();
    Assert.Equal(title, page.Title);
    var texts = VisualTreeElements.Descendants<Label>(page).Select(label => label.Text).ToArray();
    Assert.Contains("Example topic", texts);
    Assert.Contains("Issuer", texts);
    Assert.Equal(state == "rejected", texts.Contains("Missing evidence"));
    Assert.Equal(state == "revoked", texts.Contains("Role ended"));
    var path = handler.Requests.Last().PathAndQuery;
    Assert.StartsWith("/api/v1/topics/00000000-0000-7000-8000-000000000301/claims?", path, StringComparison.Ordinal);
    Assert.Contains("mine_only=true", path, StringComparison.Ordinal);
  }

  [Theory]
  [InlineData(HttpStatusCode.Forbidden, "Restricted target")]
  [InlineData(HttpStatusCode.Unauthorized, "Signed out.")]
  [InlineData(HttpStatusCode.ServiceUnavailable, "This content is unavailable.")]
  public async Task EarlierVerificationNoticeLoadsCurrentRevocationAfterManualRetry(HttpStatusCode status, string message)
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    var app = new Application();
    foreach (var key in UiMessageKey.All) app.Resources[key.Value] = UiLocalization.English.Localize(key);
    var response = JsonNode.Parse(ApiFixtureLoader.LoadResponse("native.topic-claims.page"))!;
    var claim = response["results"]![0]!;
    claim["state"] = "revoked";
    claim["revocation_reason"] = "Role ended";
    claim["rejection_reason"] = "Wrong reason";
    using var handler = new RecordingHandler([
        new(ApiFixtureLoader.LoadResponse("native.notifications.topic-claims")),
        new("""{"message":"Private details"}""", status), new(response.ToJsonString())]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var client = new VouchaApiClient(http);
    using var inbox = new NotificationsViewModel(new ApiNotificationsService(client));
    await inbox.LoadAsync(TestContext.Current.CancellationToken);
    var notice = Assert.Single(inbox.Items, row => row.Kind == "topic_claim_verified");
    var page = ClaimDecisionPage.ForNotification(notice, notice.TargetPath, client, new Session());
    Assert.NotNull(page);
    await page.LoadAsync();
    Assert.Equal("Your topic claim was verified", page.Title);
    Assert.Equal(message, Assert.Single(VisualTreeElements.Descendants<Label>(page)).Text);
    var retry = Assert.Single(VisualTreeElements.Descendants<Button>(page));
    Assert.Equal("Try Again", retry.Text);
    Assert.Equal(2, handler.Requests.Count);
    retry.SendClicked();
    await PageTestWait.WaitUntilAsync(() => VisualTreeElements.Descendants<Label>(page).Any(l => l.Text == "Role ended"));
    Assert.Equal("Your topic claim was revoked", page.Title);
    var labels = VisualTreeElements.Descendants<Label>(page).Select(label => label.Text).ToArray();
    Assert.DoesNotContain("Wrong reason", labels);
    Assert.DoesNotContain(message, labels);
    Assert.Empty(VisualTreeElements.Descendants<Button>(page));
    Assert.Equal(3, handler.Requests.Count);
    Assert.Equal(handler.Requests[1], handler.Requests[2]);
  }

  private sealed class Session : ISessionStore
  {
    public event EventHandler<SessionChangedEventArgs>? SessionChanged { add { } remove { } }
    public SessionSnapshot Current => new(new User("user-1", "claimant"));
    public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task SignOutAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
  }
}
