using System.Net;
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
    ButtonFor(queue, "claims-more").SendClicked();
    await PageTestWait.WaitUntilAsync(() => VisualTreeElements.Descendants<Label>(queue)
        .Any(label => label.Text == "Next topic"));
    Assert.Contains(VisualTreeElements.Descendants<Label>(queue), label => label.Text == "Example topic");
    Assert.DoesNotContain(VisualTreeElements.Descendants<Button>(queue), button => button.AutomationId == "claims-more");
    Assert.Contains("after=opaque%2Bnext", handler.Requests.Last().PathAndQuery);
    // A newer sign-in has already restored Current when the revocation arrives.
    queue.OnSessionChanged(session, new SessionChangedEventArgs(SessionSnapshot.Anonymous));
    Assert.Empty(VisualTreeElements.Descendants<Label>(queue));
  }

  [Fact]
  public async Task StaffCanReturnToBothQueuesAndContinueEachFromItsOwnCursor()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    _ = new Application();
    var first = JsonNode.Parse(ApiFixtureLoader.LoadResponse("native.moderation.topic-claims.pending"))!;
    first["page_info"] = new JsonObject { ["end_cursor"] = "pending+cursor", ["has_next_page"] = true };
    var verified = first.DeepClone();
    verified["claims"]![0] = JsonNode.Parse(ApiFixtureLoader.LoadResponse("native.moderation.topic-claims.verification"))!
        ["claim"]!.DeepClone();
    verified["claims"]![0]!["id"] = "confirmed";
    verified["page_info"]!["end_cursor"] = "verified/cursor";
    var next = verified.DeepClone();
    next["claims"]![0]!["id"] = "another";
    next["page_info"] = null;
    using var handler = new RecordingHandler([
        new(first.ToJsonString()), new(verified.ToJsonString()), new(next.ToJsonString()), new("""{"claims":[]}""")]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var page = new PendingTopicClaimsPage(new VouchaApiClient(http), new Session());
    await page.LoadMoreAsync();
    ButtonFor(page, "claims-verified").SendClicked();
    await WaitForButton(page, "claim-Revoke-confirmed");
    ButtonFor(page, "claims-more").SendClicked();
    await WaitForButton(page, "claim-Revoke-another");
    Assert.NotNull(ButtonFor(page, "claim-Revoke-confirmed"));
    Assert.Contains("verified_only=true", handler.PathAndQuery);
    Assert.Contains("after=verified%2Fcursor", handler.PathAndQuery);
    ButtonFor(page, "claims-pending").SendClicked();
    await WaitForButton(page, "claims-more");
    ButtonFor(page, "claims-more").SendClicked();
    await WaitForButton(page, $"claim-Verify-{first["claims"]![0]!["id"]}");
    Assert.Equal("/api/v1/admin/topic-claims?after=pending%2Bcursor", handler.PathAndQuery);
    ButtonFor(page, "claims-verified").SendClicked();
    await WaitForButton(page, "claim-Revoke-another");
    Assert.Equal(4, handler.Requests.Count);
  }

  [Theory]
  [InlineData("Verify", "verification", null)]
  [InlineData("Reject", "rejection", "Insufficient evidence")]
  [InlineData("Revoke", "revocation", "Evidence withdrawn")]
  public async Task StaffMustConfirmTheDisplayedClaimBeforeSendingOneDecision(string action, string suffix, string? reason)
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    _ = new Application();
    var pending = ApiFixtureLoader.LoadResponse("native.moderation.topic-claims.pending");
    var first = JsonNode.Parse(pending)!;
    var id = first["claims"]![0]!["id"]!.GetValue<string>();
    var responses = new List<RecordedResponse> { new(pending) };
    if (action == "Revoke")
    {
      var verified = JsonNode.Parse(ApiFixtureLoader.LoadResponse("native.moderation.topic-claims.verification"))!;
      first["claims"]![0] = verified["claim"]!.DeepClone();
      responses.Add(new(first.ToJsonString()));
    }
    responses.Add(new(ApiFixtureLoader.LoadResponse($"native.moderation.topic-claims.{suffix}")));
    using var handler = new RecordingHandler(responses);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var page = new PendingTopicClaimsPage(new VouchaApiClient(http), new Session());
    await page.LoadMoreAsync();
    if (action == "Revoke")
    {
      ButtonFor(page, "claims-verified").SendClicked();
      await WaitForButton(page, $"claim-{action}-{id}");
      Assert.Equal("/api/v1/admin/topic-claims?verified_only=true", handler.PathAndQuery);
    }
    ButtonFor(page, $"claim-{action}-{id}").SendClicked();
    var stale = ButtonFor(page, "claim-confirm");
    ButtonFor(page, "claim-cancel").SendClicked();
    stale.SendClicked();
    Assert.DoesNotContain(handler.Requests, request => request.Method == HttpMethod.Post);
    ButtonFor(page, $"claim-{action}-{id}").SendClicked();
    var confirm = ButtonFor(page, "claim-confirm");
    if (reason is not null)
    {
      var editor = Assert.Single(VisualTreeElements.Descendants<Editor>(page));
      editor.Text = "   ";
      Assert.False(confirm.IsEnabled);
      editor.Text = " " + reason + " ";
    }
    Assert.True(confirm.IsEnabled);
    Assert.DoesNotContain(handler.Requests, request => request.Method == HttpMethod.Post);
    confirm.SendClicked();
    confirm.SendClicked();
    await PageTestWait.WaitUntilAsync(() => !VisualTreeElements.Descendants<Label>(page)
        .Any(label => label.Text == "Example topic"));
    var request = Assert.Single(handler.Requests, request => request.Method == HttpMethod.Post);
    Assert.Equal($"/api/v1/admin/topic-claims/{id}/{suffix}", request.PathAndQuery);
    if (reason is null) Assert.Null(handler.RequestBody);
    else Assert.Equal(reason, JsonNode.Parse(handler.RequestBody!)![suffix + "_reason"]!.GetValue<string>());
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
    ButtonFor(page, $"claim-Verify-{claim["id"]}").SendClicked();
    var confirm = ButtonFor(page, "claim-confirm");
    session.Current = SessionSnapshot.Anonymous;
    page.OnSessionChanged(session, new SessionChangedEventArgs(session.Current));
    confirm.SendClicked();
    await page.LoadMoreAsync();
    Assert.Empty(VisualTreeElements.Descendants<Label>(page));
    Assert.Empty(VisualTreeElements.Descendants<Button>(page));
    Assert.Single(handler.Requests);
  }

  [Fact]
  public async Task StaffMfaRefusalAtVerificationRemovesEvidenceUntilAFreshRead()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    var app = new Application();
    foreach (var key in UiMessageKey.All) app.Resources[key.Value] = UiLocalization.English.Localize(key);
    var pending = ApiFixtureLoader.LoadResponse("native.moderation.topic-claims.pending");
    var id = JsonNode.Parse(pending)!["claims"]![0]!["id"];
    using var handler = new RecordingHandler([
        new(pending), new("""{"code":"STAFF_MFA_REQUIRED"}""", HttpStatusCode.Forbidden), new(pending)]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var page = new PendingTopicClaimsPage(new VouchaApiClient(http), new Session());
    await page.LoadMoreAsync();
    var verify = ButtonFor(page, $"claim-Verify-{id}");
    verify.SendClicked();
    ButtonFor(page, "claim-confirm").SendClicked();
    await PageTestWait.WaitUntilAsync(() => HasLabel(page, "Sign in with two-factor to use your staff tools"));
    Assert.False(HasLabel(page, "Public registry entry"));
    Assert.DoesNotContain(VisualTreeElements.Descendants<Button>(page), button => button.AutomationId == verify.AutomationId);
    var retry = ButtonFor(page, "claims-more");
    Assert.Equal("Try Again", retry.Text);
    retry.SendClicked();
    await WaitForButton(page, $"claim-Verify-{id}");
    Assert.Single(handler.Requests, request => request.Method == HttpMethod.Post);
    Assert.Equal("/api/v1/admin/topic-claims", handler.PathAndQuery);
  }

  [Theory]
  [InlineData(HttpStatusCode.BadGateway, "Could not load the review queue. Try again.")]
  [InlineData(HttpStatusCode.Unauthorized, "Signed out.")]
  [InlineData(HttpStatusCode.Forbidden, "Restricted target")]
  public async Task FailedPageShowsLocalizedReasonUntilRetrySucceeds(HttpStatusCode status, string message)
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    var app = new Application();
    foreach (var key in UiMessageKey.All) app.Resources[key.Value] = UiLocalization.English.Localize(key);
    using var handler = new RecordingHandler([
        new("""{"message":"internal details"}""", status),
        new(ApiFixtureLoader.LoadResponse("native.moderation.topic-claims.pending"))]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var page = new PendingTopicClaimsPage(new VouchaApiClient(http), new Session());
    await page.LoadMoreAsync();
    var error = Assert.Single(VisualTreeElements.Descendants<Label>(page), row => row.AutomationId == "claims-error");
    Assert.Equal(message, error.Text);
    var retry = ButtonFor(page, "claims-more");
    Assert.Equal("Try Again", retry.Text);
    retry.SendClicked();
    await PageTestWait.WaitUntilAsync(() => HasLabel(page, "Public registry entry"));
    Assert.DoesNotContain(VisualTreeElements.Descendants<Label>(page), row => row.AutomationId == "claims-error");
    Assert.Equal(2, handler.Requests.Count);
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task ClosingOrRevokingWithAnOutstandingReadCannotRestoreEvidence(bool close)
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    _ = new Application();
    using var handler = new HeldContinuation();
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var session = new Session();
    var staff = session.Current;
    var page = new QueuePage(new VouchaApiClient(http), session);
    page.Appear();
    Assert.Equal(1, session.Subscriptions);
    await PageTestWait.WaitUntilAsync(() => HasLabel(page, "Public registry entry"));
    var continuation = page.LoadMoreAsync();
    await handler.Started.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
    if (close) page.Disappear();
    else session.Change(new(new User("viewer", "member")));
    Assert.True(handler.Cancelled);
    Assert.Empty(VisualTreeElements.Descendants<Label>(page));
    session.Change(new(new User("other", "other", Roles: ["administrator"])));
    Assert.Equal(2, handler.Calls);
    session.Change(staff);
    if (!close)
    {
      await PageTestWait.WaitUntilAsync(() => HasLabel(page, "Fresh evidence"));
      session.Change(staff);
    }
    handler.Release.TrySetResult();
    await continuation;
    Assert.False(HasLabel(page, "Late evidence"));
    Assert.False(HasLabel(page, "Public registry entry"));
    Assert.Equal(!close, HasLabel(page, "Fresh evidence"));
    Assert.Equal(close ? 2 : 3, handler.Calls);
    if (!close) page.Disappear();
    Assert.Equal(0, session.Subscriptions);
    Assert.Empty(VisualTreeElements.Descendants<Label>(page));
  }

  [Fact]
  public async Task DelayedLossNotificationReloadsAnAlreadyRestoredViewerOnce()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    _ = new Application();
    var pending = ApiFixtureLoader.LoadResponse("native.moderation.topic-claims.pending");
    var next = JsonNode.Parse(pending)!;
    next["claims"]![0]!["evidence"] = "Restored evidence";
    using var handler = new RecordingHandler([new(pending), new(next.ToJsonString())]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var session = new Session();
    var page = new QueuePage(new VouchaApiClient(http), session);
    page.Appear();
    await PageTestWait.WaitUntilAsync(() => HasLabel(page, "Public registry entry"));
    var loss = new SessionChangedEventArgs(new SessionSnapshot(new User("viewer", "member")));
    session.Change(session.Current);
    page.OnSessionChanged(session, loss);
    await PageTestWait.WaitUntilAsync(() => HasLabel(page, "Restored evidence"));
    session.Change(session.Current);
    Assert.False(HasLabel(page, "Public registry entry"));
    Assert.Equal(2, handler.Requests.Count);
    page.Disappear();
  }

  private static bool HasLabel(PendingTopicClaimsPage page, string text) =>
      VisualTreeElements.Descendants<Label>(page).Any(row => row.Text == text);

  private sealed class QueuePage(VouchaApiClient client, Session session) : PendingTopicClaimsPage(client, session)
  {
    public void Appear() => OnAppearing();
    public void Disappear() => OnDisappearing();
  }

  private sealed class HeldContinuation : HttpMessageHandler
  {
    public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public int Calls { get; private set; }
    public bool Cancelled { get; private set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      var call = ++Calls;
      var page = JsonNode.Parse(ApiFixtureLoader.LoadResponse("native.moderation.topic-claims.pending"))!;
      if (call == 1)
        page["page_info"] = new JsonObject { ["end_cursor"] = "hold", ["has_next_page"] = true };
      else
      {
        page["claims"]![0]!["id"] = call.ToString(System.Globalization.CultureInfo.InvariantCulture);
        page["claims"]![0]!["evidence"] = call == 2 ? "Late evidence" : "Fresh evidence";
        if (call == 2)
        {
          using var registration = cancellationToken.Register(() => Cancelled = true);
          Started.TrySetResult();
          await Release.Task;
        }
      }
      return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(page.ToJsonString()) };
    }
  }

  private static Button ButtonFor(PendingTopicClaimsPage page, string id) =>
      Assert.Single(VisualTreeElements.Descendants<Button>(page), button => button.AutomationId == id);

  private static Task WaitForButton(PendingTopicClaimsPage page, string id) =>
      PageTestWait.WaitUntilAsync(() => VisualTreeElements.Descendants<Button>(page).Any(button => button.AutomationId == id));

  private sealed class Session : ISessionStore
  {
    public event EventHandler<SessionChangedEventArgs>? SessionChanged;
    public int Subscriptions => SessionChanged?.GetInvocationList().Length ?? 0;
    public void Change(SessionSnapshot snapshot)
    {
      Current = snapshot;
      SessionChanged?.Invoke(this, new SessionChangedEventArgs(snapshot));
    }
    public SessionSnapshot Current { get; set; } = new(new User("viewer", "staff", Roles: ["administrator"]));
    public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task SignOutAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
  }
}
