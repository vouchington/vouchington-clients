using System.Net;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App;
using Voucha.Client.App.Pages;
using Voucha.Client.Core;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Communities;
using Voucha.Client.Core.Support;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.App.Tests;

[Collection(MauiPageTestCollection.Name)]
public sealed class CommunityActionInvitePageLifecycleTests
{
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task InvitationDisplaysRecipientPreviewAndOnlyAllowsOneDecision(bool accept)
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    _ = new Application { Resources = { ["UiLocaleVersion"] = 0 } };
    using var handler = new RecordingHandler([
        new RecordedResponse("""{"name":"Makers"}"""),
        new RecordedResponse(accept ? """{"community_id":"community-1"}""" : """{"community_id":null}"""),
        new RecordedResponse("""{"name":null}"""),
    ]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var api = new VouchaApiClient(http);
    using var model = new CommunityActionViewModel(new ApiCommunitiesService(api), CommunityActionKind.RedeemInvite);
    var session = new SessionStore();
    var page = new CommunityActionPage(model, new TokenProvider(), api, session);
    void Lifecycle(string method) => typeof(CommunityActionPage)
        .GetMethod(method, BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(page, null);
    page.SetContext(inviteCode: "id-6728c18b-74cf-4c2a-80bb-e7c7168c905d");
    T Field<T>(string name) => Assert.IsType<T>(typeof(CommunityActionPage)
        .GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(page));
    var submit = Field<Button>("submitButton");
    var decline = Field<Button>("declineInvitation");
    Assert.False(submit.IsEnabled);
    Lifecycle("OnAppearing");
    Assert.True(submit.IsEnabled);
    Assert.True(decline.IsVisible);
    Assert.False(Field<Entry>("codeEntry").IsVisible);
    var message = Find<Label>(page, "community-invitation-message");
    Assert.Equal("You’re invited to join Makers.", message.Text);
    if (accept) await SubmitAsync(page);
    else decline.SendClicked();
    Assert.Equal(accept ? "Accepted" : "Declined", message.Text);
    Assert.False(submit.IsEnabled);
    Assert.False(decline.IsEnabled);
    Assert.Equal("/api/v1/communities/invite-decisions", handler.Requests[1].PathAndQuery);

    Lifecycle("OnDisappearing");
    Assert.Null(message.Text);
    Lifecycle("OnAppearing");
    Assert.Equal(accept ? "Accepted" : "Declined", message.Text);
    Assert.False(submit.IsEnabled);
    Assert.False(decline.IsEnabled);
    Assert.Equal(2, handler.Requests.Count);

    Lifecycle("OnDisappearing");
    session.Current = new(session.Current.Identity! with { Id = "other" });
    Lifecycle("OnAppearing");
    Assert.Null(message.Text);
    Assert.True(model.HasError);
    Assert.Equal(3, handler.Requests.Count);
    Lifecycle("OnDisappearing");
  }

  [Fact]
  public async Task ApplicationKeepsOnlyUnchangedAnswersAndFreezesAllInputsDuringSubmission()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    _ = new Application { Resources = { ["UiLocaleVersion"] = 0 } };
    var preview = new RecordedResponse("""{"application":{"id":"original","name":"Builders"}}""");
    var kept = new CommunityApplicationQuestion("keep", "original", "Why?", "text", ["A", "B"], 0, false, default, default);
    var changed = kept with { Id = "edit", Question = "First prompt", OrderIndex = 1 };
    var removed = kept with { Id = "remove", OrderIndex = 2 };
    static RecordedResponse Questions(params CommunityApplicationQuestion[] questions) =>
        new(JsonSerializer.Serialize(new CommunityApplicationQuestionsResponse(questions)));
    using var handler = new RecordingHandler([
        preview, Questions(kept, changed, removed),
        preview, Questions(kept, changed with { Question = "New prompt" }, removed),
        preview, Questions(kept with { OrderIndex = 1 }, changed with { Question = "New prompt", OrderIndex = 0 }),
        new RecordedResponse("{}"),
    ]);
    using var gate = new ApplicationGate(handler);
    using var http = new HttpClient(gate) { BaseAddress = new Uri("https://api.test") };
    var api = new VouchaApiClient(http);
    using var model = new CommunityActionViewModel(new ApiCommunitiesService(api), CommunityActionKind.Apply);
    var page = new CommunityActionPage(model, new TokenProvider(), api);
    page.SetContext("builders");
    T Field<T>(string name) => Assert.IsType<T>(typeof(CommunityActionPage)
        .GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(page));
    var fields = Field<VerticalStackLayout>("questionFields");
    Entry[] Inputs() => fields.Children.OfType<Entry>().ToArray();
    var token = TestContext.Current.CancellationToken;
    await model.LoadApplicationQuestionsAsync(token);
    Inputs()[0].Text = "Keep this";
    Inputs()[1].Text = "Old answer";
    Inputs()[2].Text = "Removed answer";
    await model.LoadApplicationQuestionsAsync(token);
    Assert.Equal("New prompt", fields.Children.OfType<Label>().ElementAt(1).Text);
    Assert.Equal("", Inputs()[1].Text);
    await model.LoadApplicationQuestionsAsync(token);
    Assert.Equal(["", "Keep this"], Inputs().Select(entry => entry.Text));
    var submission = SubmitAsync(page);
    try
    {
      await gate.Started.Task.WaitAsync(TimeSpan.FromSeconds(5), token);
      Assert.False(Field<Entry>("messageEntry").IsEnabled);
      Assert.All(Inputs(), entry => Assert.False(entry.IsEnabled));
    }
    finally
    {
      gate.Release.TrySetResult();
      await submission;
    }
    Assert.All(Inputs(), entry => Assert.True(entry.IsEnabled));
    var answers = JsonNode.Parse(handler.RequestBody!)!["answers"]!.AsObject();
    Assert.Equal(2, answers.Count);
    Assert.Equal("Keep this", answers["keep"]!.GetValue<string>());
    Assert.Equal("", answers["edit"]!.GetValue<string>());
  }

  private sealed class ApplicationGate(HttpMessageHandler inner) : DelegatingHandler(inner)
  {
    public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      if (request.Method == HttpMethod.Post)
      {
        Started.TrySetResult();
        await Release.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
      }
      return await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
    }
  }

  [Fact]
  public async Task ApplicationShowsRecipientAndKeepsDraftAfterAddressChanges()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    _ = new Application { Resources = { ["UiLocaleVersion"] = 0 } };
    using var handler = new RecordingHandler([
        new RecordedResponse("{}", HttpStatusCode.ServiceUnavailable),
        new RecordedResponse("""{"application":{"id":"original","name":"Builders"}}"""),
        new RecordedResponse("""{"questions":[]}"""),
        new RecordedResponse("""{"code":"COMMUNITY_APPLICATION_RECIPIENT_CHANGED","message":"changed"}""", HttpStatusCode.Conflict),
    ]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var api = new VouchaApiClient(http);
    using var model = new CommunityActionViewModel(new ApiCommunitiesService(api), CommunityActionKind.Apply);
    var page = new CommunityActionPage(model, new TokenProvider(), api);
    page.SetContext("builders");
    T Field<T>(string name) => Assert.IsType<T>(typeof(CommunityActionPage)
        .GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(page));
    Assert.False(Field<Button>("submitButton").IsEnabled);
    await (Task)typeof(CommunityActionPage).GetMethod("LoadApplicationQuestionsAsync",
        BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(page, null)!;
    Assert.False(Field<Button>("submitButton").IsEnabled);
    var reload = Field<Button>("reloadApplication");
    Assert.True(reload.IsVisible);
    reload.SendClicked();
    Assert.False(reload.IsVisible);
    Assert.Equal("Builders", Field<Label>("titleLabel").Text);
    Assert.True(Field<Entry>("communitySlugEntry").IsReadOnly);
    Assert.True(Field<Button>("submitButton").IsEnabled);
    Field<Entry>("messageEntry").Text = "Private draft";
    await SubmitAsync(page);
    Assert.Equal("/api/v1/communities/builders/applications", handler.Requests[3].PathAndQuery);
    Assert.Contains("\"community_id\":\"original\"", handler.Requests[3].Body!, StringComparison.Ordinal);
    Assert.Contains("another community", Field<Label>("errorLabel").Text, StringComparison.Ordinal);
    Assert.Equal("Private draft", Field<Entry>("messageEntry").Text);
    Assert.False(reload.IsVisible);
    Assert.False(Field<Button>("submitButton").IsEnabled);
  }

  [Fact]
  public async Task ModeratorInvitesPanelOpensNativeCreationWithCommunityContext()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    _ = new Application { Resources = { ["UiLocaleVersion"] = 0 } };
    var handler = new InviteHandler(false);
    var api = new VouchaApiClient(new HttpClient(handler) { BaseAddress = new Uri("https://api.test") });
    var service = DispatchProxy.Create<ICommunitiesService, InviteSurfaceService>();
    var session = new SessionStore();
    using var model = new CommunityDetailViewModel(service, session);
    using var locale = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    var services = new ServiceCollection()
        .AddSingleton<ICommunitiesService>(new ApiCommunitiesService(api))
        .AddSingleton(new AppConfig(new Uri("https://api.test"), "site-key"))
        .AddSingleton<IUiLocalization>(UiLocalization.English)
        .AddSingleton<IUiLocaleController>(locale)
        .AddSingleton<ITurnstileTokenProvider>(new TokenProvider())
        .AddSingleton(api).AddSingleton(model).AddSingleton<ISessionStore>(session)
        .AddTransient<CommunityInvitesPage>().BuildServiceProvider();
    var page = services.GetRequiredService<CommunityInvitesPage>();
    page.Slug = "community-1";
    var navigation = new NavigationPage(page);
    await model.LoadSurfaceAsync("community-1", CommunityDetailSurfaceSection.Invites, TestContext.Current.CancellationToken);

    var create = Find<Button>(page, "community-create-invite");
    create.SendClicked();
    var action = Assert.IsType<CommunityActionPage>(navigation.Navigation.NavigationStack.Last());
    Assert.Equal(CommunityActionKind.Invite, action.Kind);
    Find<Entry>(action, "community-invite-email").Text = "person@example.com";
    await SubmitAsync(action);

    Assert.Equal("/api/v1/communities/community-1/invites", handler.RequestPath);
    Assert.Equal("one-time-code", Find<Entry>(action, "community-created-invite-code").Text);
  }

  [Theory]
  [InlineData("en", "Deleted user")]
  [InlineData("es", "Usuario eliminado")]
  public async Task MetadataOnlyInviteRowRendersDeletedUser(string language, string expected)
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    _ = new Application { Resources = { ["UiLocaleVersion"] = 0 } };
    var service = DispatchProxy.Create<ICommunitiesService, InviteSurfaceService>();
    var fixture = JsonNode.Parse(File.ReadAllText(ContractPaths.ApiFixture(
        "responses/web.communities.invites.default.json")))!;
    foreach (var entry in fixture["community_invites"]!.AsObject())
    {
      entry.Value!["invited_email"] = null;
      entry.Value["invited_user_id"] = null;
    }
    ((InviteSurfaceService)service).Invites = fixture.Deserialize<CommunityInvitesResponse>(
        new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
    using var locale = new UiLocaleController(new StubDeviceLanguageProvider(language));
    using var model = new CommunityDetailViewModel(service, new SessionStore(), new UiLocalization(locale), locale);
    var page = new CommunityInvitesPage(model, new SessionStore()) { Slug = "community-1" };
    await model.LoadSurfaceAsync("community-1", CommunityDetailSurfaceSection.Invites, TestContext.Current.CancellationToken);
    var collection = Assert.IsType<CollectionView>(typeof(CommunitySectionPage)
        .GetField("rowsView", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(page));
    var row = Assert.IsAssignableFrom<View>(collection.ItemTemplate!.CreateContent());
    row.BindingContext = Assert.Single(model.Invites);
    Assert.Contains(row.GetVisualTreeDescendants().OfType<Label>(), label => label.Text == expected);
    Assert.DoesNotContain(row.GetVisualTreeDescendants().OfType<Label>(), label => label.Text == model.Invites[0].Id);
  }

  [Fact]
  public async Task InviteRowWithAKnownUserRendersAProfileLink()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    _ = new Application { Resources = { ["UiLocaleVersion"] = 0 } };
    var service = DispatchProxy.Create<ICommunitiesService, InviteSurfaceService>();
    ((InviteSurfaceService)service).Invites = JsonSerializer.Deserialize<CommunityInvitesResponse>(
        File.ReadAllText(ContractPaths.ApiFixture("responses/web.communities.invites.default.json")),
        new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
    using var model = new CommunityDetailViewModel(service, new SessionStore());
    var page = new CommunityInvitesPage(model, new SessionStore()) { Slug = "community-1" };
    await model.LoadSurfaceAsync("community-1", CommunityDetailSurfaceSection.Invites, TestContext.Current.CancellationToken);
    var collection = Assert.IsType<CollectionView>(typeof(CommunitySectionPage)
        .GetField("rowsView", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(page));
    var row = Assert.IsAssignableFrom<View>(collection.ItemTemplate!.CreateContent());
    row.BindingContext = Assert.Single(model.Invites);

    Assert.Equal("@river", Assert.Single(row.GetVisualTreeDescendants().OfType<Button>()).Text);
    Assert.Equal("/user/river", model.Invites[0].TitleLinkPath);
  }

  [Theory]
  [InlineData("member", true, false, false, true, false)]
  [InlineData("member", false, false, false, false, false)]
  [InlineData("moderator", false, false, false, true, true)]
  [InlineData(null, true, false, false, false, false)]
  [InlineData(null, true, false, true, false, false)]
  [InlineData("moderator", false, true, false, false, false)]
  public async Task InvitePanelSeparatesMemberCreationFromModeratorRevocation(
      string? membershipRole, bool memberInvitesAllowed, bool archived, bool administrator, bool canCreate, bool canRevoke)
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    _ = new Application { Resources = { ["UiLocaleVersion"] = 0 } };
    var service = DispatchProxy.Create<ICommunitiesService, InviteSurfaceService>();
    var script = (InviteSurfaceService)service;
    script.MembershipRole = membershipRole;
    script.MemberInvitesAllowed = memberInvitesAllowed;
    script.Archived = archived;
    var session = new SessionStore(administrator);
    using var model = new CommunityDetailViewModel(service, session);
    var page = new CommunityInvitesPage(model, session) { Slug = "community-1" };

    await model.LoadSurfaceAsync("community-1", CommunityDetailSurfaceSection.Invites, TestContext.Current.CancellationToken);

    var buttons = page.GetVisualTreeDescendants().OfType<Button>().Where(button => button.IsVisible).ToArray();
    Assert.Equal(canCreate, buttons.Any(button => button.AutomationId == "community-create-invite"));
    Assert.Equal(canRevoke, buttons.Any(button => button.AutomationId == "community-revoke-invite"));
  }

  [Fact]
  public async Task DelayedInviteAfterPageDisappearsDoesNotRenderOneTimeCode()
  {
    var (page, viewModel, handler) = CreatePage(deferResponse: true);
    Find<Entry>(page, "community-invite-email").Text = "person@example.com";
    var submission = SubmitAsync(page);
    await handler.RequestStarted.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

    typeof(CommunityActionPage).GetMethod("OnDisappearing", BindingFlags.Instance | BindingFlags.NonPublic)!
        .Invoke(page, null);
    Assert.Equal(LoadState.Idle, viewModel.State);
    handler.Complete("stale-code");
    await submission;

    Assert.Null(viewModel.CreatedInviteCode);
    Assert.Equal(LoadState.Idle, viewModel.State);
    Assert.False(Find<VerticalStackLayout>(page, "community-invite-code-notice").IsVisible);
    Assert.DoesNotContain(page.GetVisualTreeDescendants().OfType<Entry>(),
        entry => entry.AutomationId == "community-created-invite-code");
  }

  [Fact]
  public async Task NamedRecipientShowsSelectableLinkUntilDismissed()
  {
    var (page, model, _) = CreatePage(deferResponse: false);
    var username = Assert.IsType<Entry>(typeof(CommunityActionPage)
        .GetField("usernameEntry", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(page));
    username.Text = "ada";
    await SubmitAsync(page);
    var entry = Find<Entry>(page, "community-created-invite-code");
    Assert.Equal("https://api.test/communities/invite/one-time-code", entry.Text);
    Assert.True(entry.IsReadOnly);
    Find<Button>(page, "community-invite-code-dismiss").SendClicked();
    Assert.Null(model.CreatedInviteLink);
    Assert.Null(entry.Text);
  }

  [Fact]
  public async Task RenderedInviteCodeIsReadOnlyAndDismissButtonClearsIt()
  {
    var (page, viewModel, handler) = CreatePage(deferResponse: false);
    Find<Entry>(page, "community-invite-email").Text = "person@example.com";
    var submission = SubmitAsync(page);
    await handler.RequestStarted.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
    await submission;

    var notice = Find<VerticalStackLayout>(page, "community-invite-code-notice");
    var code = Find<Entry>(page, "community-created-invite-code");
    Assert.True(notice.IsVisible);
    Assert.True(code.IsReadOnly);
    Assert.Equal("one-time-code", code.Text);
    await SubmitAsync(page);
    Assert.Equal(1, handler.RequestCount);
    Assert.Equal("one-time-code", code.Text);
    Assert.True(notice.IsVisible);

    Find<Button>(page, "community-invite-code-dismiss").SendClicked();

    Assert.Null(viewModel.CreatedInviteCode);
    Assert.False(notice.IsVisible);
    Assert.Null(code.Text);
  }

  private static (CommunityActionPage Page, CommunityActionViewModel ViewModel, InviteHandler Handler) CreatePage(
      bool deferResponse)
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    _ = new Application();
    var handler = new InviteHandler(deferResponse);
    var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var apiClient = new VouchaApiClient(httpClient);
    var viewModel = new CommunityActionViewModel(
        new ApiCommunitiesService(apiClient),
        CommunityActionKind.Invite,
        new Voucha.Client.Core.AppConfig(new Uri("https://api.test"), "site-key"));
    var page = new CommunityActionPage(viewModel, new TokenProvider(), apiClient);
    return (page, viewModel, handler);
  }

  private static Task SubmitAsync(CommunityActionPage page) =>
      (Task)typeof(CommunityActionPage)
          .GetMethod("SubmitAsync", BindingFlags.Instance | BindingFlags.NonPublic)!
          .Invoke(page, null)!;

  private static T Find<T>(Element root, string automationId) where T : Element =>
      Assert.Single(root.GetVisualTreeDescendants().OfType<T>(), element => element.AutomationId == automationId);

  private sealed class SessionStore(bool administrator = false) : ISessionStore
  {
    public event EventHandler<SessionChangedEventArgs>? SessionChanged { add { } remove { } }
    public SessionSnapshot Current { get; set; } = new(new User(Id: "moderator-1", Username: "moderator", Roles: administrator ? ["administrator"] : [], EmailAddress: "moderator@example.com", MembershipPlan: "free"));
    public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task SignOutAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
  }

  public class InviteSurfaceService : CommunityServiceProxy
  {
    public string? MembershipRole { get; set; } = "moderator";
    public bool MemberInvitesAllowed { get; set; }
    public bool Archived { get; set; }
    public CommunityInvitesResponse? Invites { get; set; }

    protected override object? Invoke(MethodInfo? method, object?[]? args) => method?.Name switch
    {
      nameof(ICommunitiesService.FetchInvitesPageAsync) => MembershipRole is "owner" or "moderator"
          ? Task.FromResult(Invites ?? new CommunityInvitesResponse([], new PageInfo(null, false, null), new Dictionary<string, CommunityInvite>(), new Dictionary<string, PublicUser>()))
          : Task.FromException<CommunityInvitesResponse>(new HttpRequestException("Forbidden", null, HttpStatusCode.Forbidden)),
      nameof(ICommunitiesService.FetchDetailAsync) => DetailAsync((Task<CommunityResponse>)base.Invoke(method, args)!),
      _ => base.Invoke(method, args),
    };

    private async Task<CommunityResponse> DetailAsync(Task<CommunityResponse> pending)
    {
      var detail = await pending.ConfigureAwait(false);
      var role = MembershipRole;
      return detail with
      {
        Community = detail.Community with
        {
          MemberInvitesAllowedAt = MemberInvitesAllowed ? DateTimeOffset.UnixEpoch : null,
          ArchivedAt = Archived ? DateTimeOffset.UnixEpoch : null,
        },
        Membership = role is null ? null : detail.Membership! with { Role = role },
      };
    }
  }

  private sealed class TokenProvider : Voucha.Client.App.ITurnstileTokenProvider
  {
    public Task<string> GetTokenAsync(string routeAction, CancellationToken cancellationToken = default) => Task.FromResult("token");
  }

  private sealed class InviteHandler(bool deferResponse) : HttpMessageHandler
  {
    private readonly TaskCompletionSource<HttpResponseMessage> response =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    public int RequestCount { get; private set; }
    public string? RequestPath { get; private set; }

    public TaskCompletionSource RequestStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public void Complete(string code) => response.SetResult(CreateResponse(code));

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
      RequestCount++;
      RequestPath = request.RequestUri?.AbsolutePath;
      RequestStarted.TrySetResult();
      if (deferResponse)
      {
        return await response.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
      }

      return CreateResponse("one-time-code");
    }

    private static HttpResponseMessage CreateResponse(string code) => new(HttpStatusCode.OK)
    {
      Content = new StringContent(
          $$$"""{"community_invite":{"id":"invite-1","community_id":"community-1","code":"{{{code}}}","invited_user_id":null,"invited_email":"person@example.com","invited_by_id":"moderator-1","accepted_at":null,"accepted_by_id":null,"declined_at":null,"revoked_at":null,"created_at":"2026-07-01T00:00:00Z"}}""",
          Encoding.UTF8,
          "application/json"),
    };
  }
}
