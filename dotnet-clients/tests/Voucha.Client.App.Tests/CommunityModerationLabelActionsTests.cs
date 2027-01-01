using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Maui.Controls;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App;
using Voucha.Client.App.Controls;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Communities;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.App.Tests;

[Collection(MauiPageTestCollection.Name)]
public sealed partial class CommunityModerationLabelActionsTests
{
  [Fact]
  public async Task RedactedBanEvasionReportKeepsItsQueueRowWithoutSourceDetails()
  {
    using var http = new HttpClient(new FixtureHandler { Redacted = true }) { BaseAddress = new Uri("https://api.test") };
    using var model = new CommunityDetailViewModel(new ApiCommunitiesService(new VouchaApiClient(http)), new Session());
    var page = await LoadModerationPageAsync(model);
    var row = Assert.Single(Target(page).ItemsSource.Cast<CommunityModerationRow>(), item => item.HasBanEvasion);
    Assert.False(string.IsNullOrWhiteSpace(row.Title));
    Assert.Null(row.WarningTarget);
  }

  [Fact]
  public async Task PendingReportRendersPlainExcerptAndOpensTheComment()
  {
    using var handler = new FixtureHandler { Preview = true };
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var model = new CommunityDetailViewModel(new ApiCommunitiesService(new VouchaApiClient(http)), new Session());
    var page = await LoadModerationPageAsync(model);
    var list = VisualTreeElements.Descendants<CollectionView>(page)
        .Single(view => view.ItemsSource is IReadOnlyList<CommunityModerationRow> rows && rows.Any(row => row.HasExcerpt));
    var template = Assert.IsType<VerticalStackLayout>(list.ItemTemplate.CreateContent());
    template.BindingContext = model.PendingReportRows[0];
    var excerpt = VisualTreeElements.Descendants<Label>(template).Single(item => item.AutomationId == "report-excerpt");
    Assert.Contains(VisualTreeElements.Descendants<Label>(template), label => label.IsVisible && label.Text == "spam");
    Assert.Equal("**plain**", excerpt.Text);
    Assert.Equal(FlowDirection.RightToLeft, excerpt.FlowDirection);
    var shell = Assert.IsType<AppShell>(Shell.Current);
    var open = Assert.Single(VisualTreeElements.Descendants<Button>(template), button =>
        button.IsVisible && button.CommandParameter is string);
    ((IButtonController)open).SendClicked();
    Assert.Equal("/discussion/slug/comment/123", shell.LastOpenedPath);

    template.BindingContext = model.PendingReportRows[0] with { TargetPath = "/discussion/thread/comment/456" };
    ((IButtonController)open).SendClicked();
    Assert.Equal("/discussion/thread/comment/456", shell.LastOpenedPath);
    template.BindingContext = model.PendingReportRows[0] with { TargetPath = null };
    Assert.False(open.IsVisible);
    Assert.Null(open.CommandParameter);
  }

  [Fact]
  public async Task LoadedReportLabelsPopulatePickerAndSelectionDrivesOpaqueActionIds()
  {
    var handler = new FixtureHandler();
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var model = new CommunityDetailViewModel(new ApiCommunitiesService(new VouchaApiClient(http)), new Session());
    var page = await LoadModerationPageAsync(model);
    var picker = Assert.Single(VisualTreeElements.Descendants<Picker>(page),
        element => element.AutomationId == "community-moderation-target");
    var report = JsonSerializer.Deserialize<CommunityPendingReportsResponse>(
        Fixture("native.community.pending-reports.paginated"), VouchaApiJson.Options)!.Reports[0];
    var selected = Assert.Single(picker.ItemsSource.Cast<CommunityModerationRow>(), row => row.Id == report.Id);
    Assert.Equal(report.TargetLabel, selected.Title);
    Assert.Equal(nameof(CommunityModerationRow.Title), Assert.IsType<Binding>(picker.ItemDisplayBinding).Path);
    Assert.DoesNotContain(VisualTreeElements.Descendants<Entry>(page), entry =>
        entry.Placeholder == UiLocalization.English.Localize(UiMessageKey.NativeDotnetCsharpCommunitiesPostId) ||
        entry.Placeholder == UiLocalization.English.Localize(UiMessageKey.NativeDotnetCsharpCommunitiesUserId));
    picker.SelectedItem = selected;
    var resolve = Assert.Single(VisualTreeElements.Descendants<Button>(page), button =>
        button.Text == UiLocalization.English.Localize(UiMessageKey.NativeDotnetCsharpCommunitiesResolveReport));
    Assert.True(resolve.IsEnabled);
    resolve.SendClicked();
    await PageTestWait.WaitUntilAsync(() => handler.MutatedPath is not null);
    Assert.Equal($"/api/v1/communities/test-community/reports/{report.Id}", handler.MutatedPath);
    Assert.Equal("reviewed", JsonDocument.Parse(handler.MutatedBody!).RootElement.GetProperty("status").GetString());
  }

  [Theory]
  [InlineData("Warn", 0, "community-moderation-reason", "community-moderation-reason-count")]
  [InlineData("ReviewPost", 1, "community-moderation-private-note", "community-moderation-private-note-count")]
  public async Task ReasonIsSentUpToTheServerLimitAndKeptUnsentPastIt(
      string action, int postStatusIndex, string boxId, string countId)
  {
    var handler = new FixtureHandler();
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var model = new CommunityDetailViewModel(new ApiCommunitiesService(new VouchaApiClient(http)), new Session());
    var page = await LoadModerationPageAsync(model);
    var picker = Target(page);
    var button = Action(page, action == "Warn"
        ? UiMessageKey.NativeDotnetCsharpCommunitiesWarn
        : UiMessageKey.NativeDotnetCsharpCommunitiesReviewPost);
    picker.SelectedItem = picker.ItemsSource.Cast<CommunityModerationRow>().First(row => row.UserId is not null);
    PostStatus(page).SelectedIndex = postStatusIndex;
    var box = Box(page, boxId);
    var count = Assert.Single(VisualTreeElements.Descendants<Label>(page), element => element.AutomationId == countId);

    box.Text = new string('a', 1001);
    Assert.False(button.IsEnabled);
    Assert.True(count.IsVisible);
    Assert.Equal("1001 characters", count.Text);
    Assert.Equal(1001, box.Text.Length);

    box.Text = new string('a', 1000);
    Assert.True(button.IsEnabled);
    Assert.False(count.IsVisible);
    button.SendClicked();
    await PageTestWait.WaitUntilAsync(() => handler.MutatedPath is not null);
    var body = JsonDocument.Parse(handler.MutatedBody!).RootElement;
    Assert.Equal(box.Text, body.GetProperty(action == "Warn" ? "reason" : "private_note").GetString());
  }

  [Theory]
  [InlineData("Spam", """{"status":"rejected","reason_code":"staff_rejected","private_note":"Spam"}""")]
  [InlineData("  ", """{"status":"rejected","reason_code":"staff_rejected"}""")]
  public async Task StaffRejectingAPostSendOnlyWhatThePrivateNoteHolds(string typed, string expected)
  {
    var handler = new FixtureHandler();
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var model = new CommunityDetailViewModel(new ApiCommunitiesService(new VouchaApiClient(http)), new Session());
    var page = await LoadModerationPageAsync(model);
    var picker = Target(page);
    picker.SelectedItem = picker.ItemsSource.Cast<CommunityModerationRow>().First(row => row.PostId is not null);
    PostStatus(page).SelectedIndex = 1;
    Box(page, "community-moderation-reason").Text = "Typed for a warning";
    Box(page, "community-moderation-private-note").Text = typed;

    Action(page, UiMessageKey.NativeDotnetCsharpCommunitiesReviewPost).SendClicked();
    await PageTestWait.WaitUntilAsync(() => handler.MutatedPath is not null);

    Assert.Equal(expected, handler.MutatedBody);
  }

  [Theory]
  [InlineData(null)]
  [InlineData("moderator")]
  [InlineData("administrator")]
  public async Task RejectionDisclosureFollowsTheSelectedPostAndViewer(string? staffRole)
  {
    var handler = new FixtureHandler { WaitingFixtures = true };
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var session = new Session { Roles = staffRole is null ? [] : [staffRole] };
    using var model = new CommunityDetailViewModel(new ApiCommunitiesService(new VouchaApiClient(http)), session);
    var page = await LoadModerationPageAsync(model, session);
    var target = Target(page);
    var status = PostStatus(page);
    var disclosure = Assert.Single(VisualTreeElements.Descendants<Label>(page),
        label => label.AutomationId == "community-moderation-author-sees-reason");
    Assert.Equal("The author will see this reason on the rejected post.", disclosure.Text);
    var rows = target.ItemsSource.Cast<CommunityModerationRow>().ToArray();
    target.SelectedItem = Assert.Single(rows, row => row.ReportId is null && row.AutomodHold is null);
    Assert.False(disclosure.IsVisible);
    status.SelectedIndex = 1;
    Assert.Equal(staffRole is null, disclosure.IsVisible);
    target.SelectedItem = Assert.Single(rows, row => row.AutomodHold is not null);
    Assert.False(disclosure.IsVisible);
    target.SelectedItem = Assert.Single(rows, row => row.ReportId is not null);
    Assert.Equal(staffRole is null, disclosure.IsVisible);
    status.SelectedIndex = 0;
    Assert.False(disclosure.IsVisible);
  }

  [Fact]
  public async Task StaffRejectingAPostTypeAPrivateNoteThatAWarningNeverSends()
  {
    var handler = new FixtureHandler();
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var model = new CommunityDetailViewModel(new ApiCommunitiesService(new VouchaApiClient(http)), new Session());
    var page = await LoadModerationPageAsync(model);
    var picker = Target(page);
    var note = Box(page, "community-moderation-private-note");
    var reason = Box(page, "community-moderation-reason");
    picker.SelectedItem = picker.ItemsSource.Cast<CommunityModerationRow>()
        .First(row => row.PostId is not null && row.UserId is not null);
    Assert.False(note.IsVisible);

    PostStatus(page).SelectedIndex = 1;

    Assert.True(note.IsVisible);
    Assert.Equal("Private note (the author does not see it)", note.Placeholder);
    Assert.Equal(UiLocalization.English.Localize(UiMessageKey.NativeDotnetCsharpCommunitiesReason), reason.Placeholder);
    note.Text = "Only staff read this";
    reason.Text = "Please stop";
    Action(page, UiMessageKey.NativeDotnetCsharpCommunitiesWarn).SendClicked();
    await PageTestWait.WaitUntilAsync(() => handler.MutatedPath is not null);
    Assert.Equal("Please stop", JsonDocument.Parse(handler.MutatedBody!).RootElement.GetProperty("reason").GetString());
    Assert.DoesNotContain("Only staff read this", handler.MutatedBody!, StringComparison.Ordinal);
  }

  [Theory]
  [InlineData(true, "report-version")]
  [InlineData(false, "first")]
  public async Task ACommunityModeratorSendsTheReasonAndSelectedVersion(bool report, string version)
  {
    var handler = new FixtureHandler { ReportVersion = "report-version" };
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var session = new Session { Roles = [] };
    using var model = new CommunityDetailViewModel(new ApiCommunitiesService(new VouchaApiClient(http)), session);
    var page = await LoadModerationPageAsync(model, session);
    var picker = Target(page);
    var reason = Box(page, "community-moderation-reason");
    picker.SelectedItem = picker.ItemsSource.Cast<CommunityModerationRow>()
        .First(row => row.PostId is not null && (row.ReportId is not null) == report);

    PostStatus(page).SelectedIndex = 1;

    Assert.False(Box(page, "community-moderation-private-note").IsVisible);
    Assert.False(Assert.Single(VisualTreeElements.Descendants<Label>(page),
        label => label.AutomationId == "community-moderation-author-sees-reason").IsVisible);
    Assert.Equal(UiLocalization.English.Localize(UiMessageKey.NativeDotnetCsharpCommunitiesReason), reason.Placeholder);
    reason.Text = "Needs sources";
    Action(page, UiMessageKey.NativeDotnetCsharpCommunitiesReviewPost).SendClicked();
    await PageTestWait.WaitUntilAsync(() => handler.MutatedPath is not null);
    Assert.Equal($$"""{"status":"rejected","reason_code":"staff_rejected","reason":"Needs sources","review_version":"{{version}}"}""",
        handler.MutatedBody);
  }

  [Fact]
  public async Task AReportRowWithNoUserOffersTheWarningAndSendsOnlyTheReport()
  {
    var handler = new FixtureHandler { OmitTargetUsers = true };
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var model = new CommunityDetailViewModel(new ApiCommunitiesService(new VouchaApiClient(http)), new Session());
    var page = await LoadModerationPageAsync(model);
    var picker = Assert.Single(VisualTreeElements.Descendants<Picker>(page),
        element => element.AutomationId == "community-moderation-target");
    var reason = Assert.Single(VisualTreeElements.Descendants<Entry>(page),
        element => element.AutomationId == "community-moderation-reason");
    var button = Assert.Single(VisualTreeElements.Descendants<Button>(page), element =>
        element.Text == UiLocalization.English.Localize(UiMessageKey.NativeDotnetCsharpCommunitiesWarn));
    var row = picker.ItemsSource.Cast<CommunityModerationRow>().First(row => row.ReportId is not null);
    Assert.Null(row.UserId);

    picker.SelectedItem = row;
    reason.Text = "Be civil";
    Assert.True(button.IsEnabled);
    button.SendClicked();
    await PageTestWait.WaitUntilAsync(() => handler.MutatedPath is not null);

    var body = JsonDocument.Parse(handler.MutatedBody!).RootElement;
    Assert.Equal(["reason", "reportId"], body.EnumerateObject().Select(property => property.Name).Order());
    Assert.Equal(row.ReportId, body.GetProperty("reportId").GetString());
  }

  [Fact]
  public async Task ApprovingIsNotHeldBackByAReasonItDoesNotSend()
  {
    var handler = new FixtureHandler();
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var model = new CommunityDetailViewModel(new ApiCommunitiesService(new VouchaApiClient(http)), new Session());
    var page = await LoadModerationPageAsync(model);
    var picker = Assert.Single(VisualTreeElements.Descendants<Picker>(page),
        element => element.AutomationId == "community-moderation-target");
    var reason = Assert.Single(VisualTreeElements.Descendants<Entry>(page),
        element => element.AutomationId == "community-moderation-reason");
    var button = Assert.Single(VisualTreeElements.Descendants<Button>(page), element =>
        element.Text == UiLocalization.English.Localize(UiMessageKey.NativeDotnetCsharpCommunitiesReviewPost));
    picker.SelectedItem = picker.ItemsSource.Cast<CommunityModerationRow>().First(row => row.ReviewVersion is not null);

    reason.Text = new string('a', 1001);
    Assert.True(button.IsEnabled);
  }

  [Fact]
  public async Task AWaitingLinkPostShowsItsDestinationAndARefusedRejectionKeepsTheTypedReason()
  {
    var handler = new FixtureHandler { MutationStatus = HttpStatusCode.Conflict };
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var model = new CommunityDetailViewModel(new ApiCommunitiesService(new VouchaApiClient(http)), new Session());
    var page = await LoadModerationPageAsync(model);
    var picker = Assert.Single(VisualTreeElements.Descendants<Picker>(page),
        element => element.AutomationId == "community-moderation-target");
    var status = Assert.Single(VisualTreeElements.Descendants<Picker>(page),
        element => element.AutomationId == "community-post-review-status");
    var reason = Box(page, "community-moderation-private-note");
    var destination = Assert.Single(VisualTreeElements.Descendants<Label>(page),
        element => element.AutomationId == "community-moderation-destination");
    var button = Assert.Single(VisualTreeElements.Descendants<Button>(page), element =>
        element.Text == UiLocalization.English.Localize(UiMessageKey.NativeDotnetCsharpCommunitiesReviewPost));

    picker.SelectedItem = picker.ItemsSource.Cast<CommunityModerationRow>().First(row => row.ReviewVersion is not null);
    Assert.Equal("https://example.com/story", destination.Text);
    Assert.True(destination.IsVisible);
    status.SelectedIndex = 1;
    reason.Text = "Needs sources";
    button.SendClicked();
    await PageTestWait.WaitUntilAsync(() => model.ErrorMessage is not null);

    Assert.Equal("Needs sources", reason.Text);
    Assert.Equal(UiLocalization.English.Localize(UiMessageKey.NativeCommunitiesPostAlreadyDecided), model.ErrorMessage);
  }

  [Fact]
  public async Task ApprovalIsNotOfferedForARowWithoutAVersion()
  {
    var handler = new FixtureHandler();
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var model = new CommunityDetailViewModel(new ApiCommunitiesService(new VouchaApiClient(http)), new Session());
    var page = await LoadModerationPageAsync(model);
    var picker = Assert.Single(VisualTreeElements.Descendants<Picker>(page),
        element => element.AutomationId == "community-moderation-target");
    var button = Assert.Single(VisualTreeElements.Descendants<Button>(page), element =>
        element.Text == UiLocalization.English.Localize(UiMessageKey.NativeDotnetCsharpCommunitiesReviewPost));

    picker.SelectedItem = picker.ItemsSource.Cast<CommunityModerationRow>()
        .First(row => row.PostId is not null && row.ReviewVersion is null);

    Assert.False(button.IsEnabled);
  }

  [Fact]
  public async Task RecycledReportExcerptReplacesAndClearsTheScreenReaderLanguage()
  {
    using var http = new HttpClient(new FixtureHandler { Preview = true }) { BaseAddress = new Uri("https://api.test") };
    using var model = new CommunityDetailViewModel(new ApiCommunitiesService(new VouchaApiClient(http)), new Session());
    var page = await LoadModerationPageAsync(model);
    var list = VisualTreeElements.Descendants<CollectionView>(page)
        .Single(view => view.ItemsSource is IReadOnlyList<CommunityModerationRow> rows && rows.Any(row => row.HasExcerpt));
    var template = Assert.IsType<VerticalStackLayout>(list.ItemTemplate.CreateContent());
    var row = model.PendingReportRows.First(item => item.HasExcerpt);
    template.BindingContext = row;
    var excerpt = Assert.Single(VisualTreeElements.Descendants<AuthoredLabel>(template), label => label.AutomationId == "report-excerpt");
    Assert.Equal("ar", excerpt.LanguageTag);
    var source = Assert.IsType<AuthoredContentText>(row.TargetContent);
    template.BindingContext = row with { TargetContent = source with { Preview = new("Bonjour", false, null, "fr-CA") } };
    Assert.Equal("fr", excerpt.LanguageTag);
    Assert.Equal(FlowDirection.LeftToRight, excerpt.FlowDirection);
    template.BindingContext = row with { TargetContent = source with { Preview = new("Plain", false, null, null) } };
    Assert.Null(excerpt.LanguageTag);
    Assert.Equal(FlowDirection.MatchParent, excerpt.FlowDirection);
  }

  private static Picker Target(Page page) => Assert.Single(VisualTreeElements.Descendants<Picker>(page),
      element => element.AutomationId == "community-moderation-target");

  private static Picker PostStatus(Page page) => Assert.Single(VisualTreeElements.Descendants<Picker>(page),
      element => element.AutomationId == "community-post-review-status");

  private static Entry Box(Page page, string automationId) => Assert.Single(VisualTreeElements.Descendants<Entry>(page),
      element => element.AutomationId == automationId);

  private static Button Action(Page page, UiMessageKey key) => Assert.Single(VisualTreeElements.Descendants<Button>(page),
      element => element.Text == UiLocalization.English.Localize(key));

  private sealed class ModerationApplication : Application
  {
    protected override Window CreateWindow(Microsoft.Maui.IActivationState? activationState) => new(new AppShell());
  }

  private static async Task<CommunityModerationPage> LoadModerationPageAsync(
      CommunityDetailViewModel model, ISessionStore? session = null)
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    UiCopy.UseLocalization(UiLocalization.English);
    var app = new ModerationApplication();
    ((Microsoft.Maui.IApplication)app).CreateWindow(null!);
    foreach (var key in UiMessageKey.All)
      Application.Current!.Resources[key.Value] = UiLocalization.English.Localize(key);
    var page = new CommunityModerationPage(model, session ?? new Session(), new ServiceCollection().BuildServiceProvider());
    await model.LoadSurfaceAsync("test-community", CommunityDetailSurfaceSection.Moderation,
        TestContext.Current.CancellationToken);
    return page;
  }

  private static string Fixture(string id)
  {
    using var manifest = JsonDocument.Parse(File.ReadAllText(ContractPaths.ApiFixture("manifest.json")));
    var file = manifest.RootElement.GetProperty("fixtures").EnumerateArray()
        .Single(entry => entry.GetProperty("id").GetString() == id).GetProperty("bodyFile").GetString()!;
    return File.ReadAllText(ContractPaths.ApiFixture(file));
  }

  private sealed class Session : ISessionStore
  {
    public event EventHandler<SessionChangedEventArgs>? SessionChanged;
    public IReadOnlyList<string> Roles { get; set; } = ["administrator"];
    public void SetRoles(params string[] roles)
    {
      Roles = roles;
      SessionChanged?.Invoke(this, new SessionChangedEventArgs(Current));
    }
    public SessionSnapshot Current => new(new User("moderator-1", "moderator", Roles: Roles));
    public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task SignOutAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
  }

  private sealed class FixtureHandler : HttpMessageHandler
  {
    public string? MutatedPath { get; private set; }
    public string? MutatedBody { get; private set; }
    public HttpStatusCode MutationStatus { get; init; } = HttpStatusCode.NoContent;
    public bool? Deleted { get; init; }
    public bool Preview { get; init; }
    public string? ReportVersion { get; init; }
    public bool OmitTargetUsers { get; init; }
    public bool WaitingFixtures { get; init; }
    public bool Redacted { get; init; }
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      var path = request.RequestUri!.AbsolutePath;
      if (request.Method == HttpMethod.Patch || request.Method == HttpMethod.Post)
      {
        MutatedBody = await request.Content!.ReadAsStringAsync(cancellationToken);
        MutatedPath = path;
        return new HttpResponseMessage(MutationStatus);
      }
      var fixture = path.Split('/').Last() switch
      {
        "test-community" => "web.communities.show.default",
        "members" => "web.communities.members.default",
        "posts" => "web.communities.posts.default",
        "counts" => "web.communities.list-items.counts.default",
        "moderator-stats" => "web.communities.moderator-stats.default",
        "moderation-queue" when WaitingFixtures => "native.communities.moderation-queue.waiting",
        "pending" when WaitingFixtures => "native.community.pending-reports.waiting",
        "moderation-queue" => "native.communities.moderation-queue.held.default",
        "pending" => "native.community.pending-reports.paginated",
        _ => throw new InvalidOperationException($"Unexpected request {path}"),
      };
      var body = Fixture(fixture);
      if (Deleted is bool deleted && path.Split('/').Last() is "pending" or "moderation-queue")
        return Ok(WithIdentities(body, deleted, path.EndsWith("/pending", StringComparison.Ordinal)), request);
      if (Redacted && path.EndsWith("/pending", StringComparison.Ordinal))
      {
        var pending = JsonNode.Parse(body)!;
        var report = pending["reports"]![0]!.AsObject();
        foreach (var field in new[] { "reporter_user_id", "reporter_username", "note", "automatic_judgement_enabled" })
          report.Remove(field);
        report["community_ban_evasion"] = new JsonObject { ["community_id"] = "c1", ["community_slug"] = "builders" };
        body = pending.ToJsonString();
      }
      if (Preview && path.EndsWith("/pending", StringComparison.Ordinal))
      {
        var pending = JsonNode.Parse(body)!;
        var report = pending["reports"]![0]!;
        report["target_path"] = "/discussion/slug/comment/123";
        report["target_available"] = true;
        report["target_content"] = JsonNode.Parse("""
            {"kind":"comment","text":"Thread","declared_language":"en","lingua_rs_detected_language":null,
            "preview":{"text":"**plain**","truncated":true,"declared_language":null,"lingua_rs_detected_language":"ar"}}
            """);
        body = pending.ToJsonString();
      }
      if (ReportVersion is not null && path.EndsWith("/pending", StringComparison.Ordinal))
      {
        var pending = JsonNode.Parse(body)!;
        pending["reports"]![0]!["target_review_version"] = ReportVersion;
        body = pending.ToJsonString();
      }
      if (OmitTargetUsers)
        body = body.Replace("\"target_user_id\"", "\"omitted_target_user_id\"", StringComparison.Ordinal);
      return Ok(!WaitingFixtures && path.EndsWith("/moderation-queue", StringComparison.Ordinal)
          ? WaitingLinkPost(body)
          : body, request);
    }

    private static string WaitingLinkPost(string body)
    {
      var queue = JsonNode.Parse(body)!;
      queue["entries"]![0]!["review_version"] = "first";
      queue["entries"]![0]!["link_url"] = "https://example.com/story";
      return queue.ToJsonString();
    }

    private static HttpResponseMessage Ok(string body, HttpRequestMessage request) =>
        new(HttpStatusCode.OK)
        {
          Content = new StringContent(body, Encoding.UTF8, "application/json"),
          RequestMessage = request,
        };
  }
}
