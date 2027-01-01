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
  [Fact]
  public async Task ThrottledClaimLookupShowsOnlyTheCurrentWait()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    var app = new Application();
    using var controller = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    using var scope = UiCopy.PushLocalization(new UiLocalization(controller));
    using var version = new UiLocaleVersion(controller);
    app.Resources["UiLocaleVersion"] = version;
    foreach (var key in UiMessageKey.All) app.Resources[key.Value] = UiLocalization.English.Localize(key);
    using var inboxHttp = new HttpClient(new RecordingHandler(ApiFixtureLoader.LoadResponse("native.notifications.topic-claims")))
        { BaseAddress = new Uri("https://api.test") };
    using var inbox = new NotificationsViewModel(new ApiNotificationsService(new VouchaApiClient(inboxHttp)));
    await inbox.LoadAsync(TestContext.Current.CancellationToken);
    var notice = Assert.Single(inbox.Items, row => row.Kind == "topic_claim_verified");
    using var handler = new ThrottledClaims();
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var page = ClaimDecisionPage.ForNotification(notice, notice.TargetPath, new VouchaApiClient(http), new Session(), new Clock());
    Assert.NotNull(page);
    await page.LoadAsync();
    var guidance = UiLocalization.English.Localize(UiMessageKey.SharedRateLimitRetryLater);
    var instant = Clock.Now.AddSeconds(75).ToLocalTime();
    var expected = instant.ToString("G", UiCopy.CurrentLocalization.Culture);
    Assert.Equal([guidance, expected], VisualTreeElements.Descendants<Label>(page).Select(label => label.Text));
    controller.ApplySavedLocale("es");
    var spanish = instant.ToString("G", UiCopy.CurrentLocalization.Culture);
    Assert.NotEqual(expected, spanish);
    Assert.Equal(spanish, VisualTreeElements.Descendants<Label>(page).Last().Text);
    Assert.Equal(1, handler.Requests);
    await page.LoadAsync();
    Assert.Equal(guidance, Assert.Single(VisualTreeElements.Descendants<Label>(page)).Text);
  }

  private sealed class Clock : TimeProvider
  {
    public static readonly DateTimeOffset Now = new(2026, 3, 4, 12, 0, 0, TimeSpan.Zero);
    public override DateTimeOffset GetUtcNow() => Now;
  }

  private sealed class ThrottledClaims : HttpMessageHandler
  {
    public int Requests { get; private set; }
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
      if (++Requests == 1) response.Headers.RetryAfter = new(TimeSpan.FromSeconds(75));
      return Task.FromResult(response);
    }
  }

  private static void PrepareInbox()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    var app = new Application();
    foreach (var key in new[] { "Body", "Eyebrow", "Headline", "Metadata" }) app.Resources[key] = new Style(typeof(Label));
    app.Resources["UiLocalizedValue"] = new UiLocalizedValueConverter(UiLocalization.English);
    app.Resources["UiLocaleVersion"] = new UiLocaleVersion(new UiLocaleController(new StubDeviceLanguageProvider("en")));
    app.Resources["AccentColor"] = Colors.Blue;
    foreach (var key in UiMessageKey.All) app.Resources[key.Value] = UiLocalization.English.Localize(key);
  }

  [Fact]
  public async Task SenderNoteWrapsWithoutConsumingTheExcerptLineLimit()
  {
    PrepareInbox();
    var note = string.Concat(Enumerable.Repeat("Read this part.\n", 30)) + "Last line";
    var page = JsonNode.Parse("""
        {
          "results":[{"id":"n"}],"page_info":{"has_next_page":false},
          "notifications":{"n":{"id":"n","kind":"post_manual_send","post_id":"p1","sent_by_id":"u3"}},
          "actors":{"u3":{"id":"u3","username":"carol"}},
          "posts":{"p1":{"id":"p1","post_type":"review","snippet":"Hello world"}}
        }
        """)!;
    page["public_texts"] = new JsonObject { ["n"] = note };
    using var http = new HttpClient(new RecordingHandler(page.ToJsonString())) { BaseAddress = new Uri("https://api.test") };
    var client = new VouchaApiClient(http);
    using var model = new NotificationsViewModel(new ApiNotificationsService(client));
    var inbox = new NotificationsPage(model, new AppShell(), client, new Session(), NullLogger<NotificationsPage>.Instance);
    var list = Assert.Single(VisualTreeElements.Descendants<CollectionView>(inbox));
    var card = Assert.IsType<Border>(list.ItemTemplate.CreateContent());
    await model.LoadAsync(TestContext.Current.CancellationToken);
    card.BindingContext = Assert.Single(model.Items);
    var labels = VisualTreeElements.Descendants<Label>(card).ToList();
    Assert.Contains(labels, label => label.Text == "@carol sent you a review");
    var senderNote = Assert.Single(labels, label => label.Text == note);
    Assert.True(senderNote.IsVisible);
    var report = Assert.Single(VisualTreeElements.Descendants<DeliveryReportButton>(card));
    Assert.True(report.IsVisible);
    Assert.Equal("n", report.Target?.DeliveryId);
    Assert.Equal("u3", report.Target?.SenderId);
    Assert.Equal("\u2068שלום\u2069\n\u2068<b>text</b>\u2069", DeliveryReportButton.IsolatedPreview("שלום\n<b>text</b>"));
    var action = ((IDeliveryReportHost)inbox).Reports.For(report.Target);
    Assert.NotNull(action);
    using var accepted = new HttpClient(new RecordingHandler("", HttpStatusCode.NoContent))
        { BaseAddress = new Uri("https://api.test") };
    Assert.True(await action.SubmitAsync(new VouchaApiClient(accepted), "spam", null, "proof", TestContext.Current.CancellationToken));
    Assert.False(report.IsEnabled);
    Assert.Equal("Report submitted", report.Text);
    report.Target = null;
    Assert.False(report.IsVisible);
    Assert.Equal(-1, senderNote.MaxLines);
    Assert.Equal(Microsoft.Maui.LineBreakMode.CharacterWrap, senderNote.LineBreakMode);
    Assert.Equal(3, Assert.Single(labels, label => label.Text == "Hello world").MaxLines);
  }

  [Theory]
  [InlineData("verified", "Your topic claim was verified")]
  [InlineData("rejected", "Your topic claim was rejected")]
  [InlineData("revoked", "Your topic claim was revoked")]
  public async Task OpenDecisionFromInbox(string state, string title)
  {
    PrepareInbox();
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
