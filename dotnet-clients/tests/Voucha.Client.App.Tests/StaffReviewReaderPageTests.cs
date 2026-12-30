using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Moderation;
using Voucha.Client.Core.Navigation;
using Voucha.Client.Core.Tests.Api;
using Voucha.Client.Core.Tests.Moderation;
using Xunit;

namespace Voucha.Client.App.Tests;

[Collection(MauiPageTestCollection.Name)]
public sealed class StaffReviewReaderPageTests
{
  private const string Target = "00000000-0000-7000-8000-000000000911";

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task StaffToolsRenderUnnamedAndDeletedPeopleAndClearOnDenial(bool notes)
  {
    Prepare();
    using var locale = UiCopy.PushLocalization(UiLocalization.English);
    using var model = new ModerationReportsViewModel(new Reports(), new NavigationViewer(true, ["moderator"], IdentityId: "staff"));
    await model.SetFiltersAsync(ModerationReportStatus.Reviewed, ModerationReportsMode.Flat,
        ModerationReportSort.CreatedAtDesc, TestContext.Current.CancellationToken);
    var session = new Session();
    var first = notes ? Notes() : Notices();
    using var handler = new RecordingHandler([new(first), new("private_error", HttpStatusCode.ServiceUnavailable),
        new("private_denial", HttpStatusCode.Forbidden)]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var page = new ModerationReportsPage(model, new VouchaApiClient(http), session);
    var navigation = new NavigationPage(page);
    var link = ButtonFor(page, notes ? "report-moderator-notes" : "copyright-staydown-matches");
    Assert.True(link.IsVisible);
    Assert.Empty(handler.Requests);
    link.SendClicked();
    var reader = Assert.IsType<StaffReviewReaderPage>(navigation.Navigation.NavigationStack.Last());
    await reader.LoadMoreAsync();
    var labels = Labels(reader);
    Assert.Contains("Unnamed user", labels);
    Assert.Contains("Deleted user", labels);
    Assert.DoesNotContain("former-handle", labels);
    Assert.DoesNotContain(labels, text => text?.Contains("private", StringComparison.Ordinal) == true);
    if (notes)
    {
      Assert.Contains("Fixture community", labels);
      Assert.Contains("Observed repeated spam.", labels);
      Assert.Equal($"/api/v1/users/{Target}/mod-notes?limit=20", Assert.Single(handler.Requests).PathAndQuery);
    }
    else
    {
      Assert.Contains("Case notice-one", labels);
      Assert.Contains("Image ID", labels);
      Assert.Contains("first-image", labels);
      Assert.Contains("second-image", labels);
      Assert.Contains("Only some matches are shown.", labels);
      Assert.Equal("/api/v1/copyright-notices/review-queue?limit=20", Assert.Single(handler.Requests).PathAndQuery);
    }
    ButtonFor(reader, "staff-read-more").SendClicked();
    await PageTestWait.WaitUntilAsync(() => VisualTreeElements.Descendants<Button>(reader).Any(b => b.Text == "Try Again"));
    Assert.Contains("Deleted user", Labels(reader));
    Assert.DoesNotContain("private_error", Labels(reader));
    ButtonFor(reader, "staff-read-more").SendClicked();
    await PageTestWait.WaitUntilAsync(() => Labels(reader).Contains("Restricted target", StringComparer.Ordinal));
    Assert.DoesNotContain("Deleted user", Labels(reader));
    Assert.DoesNotContain("private_denial", Labels(reader));
    Assert.Empty(VisualTreeElements.Descendants<Button>(reader));
    Assert.Equal(handler.Requests[1], handler.Requests[2]);
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task ChangingLanguageRefreshesExistingStaffRowsWithoutLoadingAnotherPage(bool notes)
  {
    Prepare();
    using var locale = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    using var version = new UiLocaleVersion(locale);
    var copy = new UiLocalization(locale);
    using var scope = UiCopy.PushLocalization(copy);
    Application.Current!.Resources["UiLocaleVersion"] = version;
    using var handler = new RecordingHandler(notes ? Notes() : Notices());
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var reader = new StaffReviewReaderPage(new StaffReviewAccess(new VouchaApiClient(http), new Session(), "staff"),
        notes ? Target : null);
    await reader.LoadMoreAsync();
    var before = VisualTreeElements.Descendants<Label>(reader).ToArray();
    var more = ButtonFor(reader, "staff-read-more");
    var instant = notes ? new DateTimeOffset(2026, 6, 1, 12, 0, 0, TimeSpan.Zero)
        : new DateTimeOffset(2026, 7, 1, 11, 45, 0, TimeSpan.Zero);
    var previousDate = copy.FormatDateTime(instant, TimeZoneInfo.Local);
    Assert.Contains(previousDate, Labels(reader));
    locale.ApplySavedLocale("fr");

    var labels = Labels(reader);
    Assert.Contains("Utilisateur sans nom", labels);
    Assert.Contains("Utilisateur supprimé", labels);
    Assert.DoesNotContain("former-handle", labels);
    Assert.Contains(copy.FormatDateTime(instant, TimeZoneInfo.Local), labels);
    Assert.DoesNotContain(previousDate, labels);
    if (notes) Assert.Contains("Observed repeated spam.", labels);
    else
    {
      Assert.Contains("Dossier notice-one", labels);
      Assert.DoesNotContain("Case notice-one", labels);
      Assert.Contains("second-image", labels);
    }
    Assert.Equal(before, VisualTreeElements.Descendants<Label>(reader));
    Assert.Same(more, ButtonFor(reader, "staff-read-more"));
    Assert.Single(handler.Requests);
  }

  [Theory]
  [InlineData(true, "No moderator notes on this page.")]
  [InlineData(false, "No matches on this page.")]
  public async Task StaffPagesHideDeletedNotesAndShowAnEmptyResult(bool notes, string empty)
  {
    Prepare();
    using var locale = UiCopy.PushLocalization(UiLocalization.English);
    var payload = JsonNode.Parse(notes ? Notes() : Notices())!;
    payload["page_info"] = new JsonObject { ["has_next_page"] = false };
    if (notes)
    {
      foreach (var note in payload["notes"]!.AsArray()) note!["deleted_at"] = "2026-07-01T10:00:00Z";
    }
    else payload["copyright_notices"]!.AsArray().RemoveAt(1);
    using var handler = new RecordingHandler(payload.ToJsonString());
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var access = new StaffReviewAccess(new VouchaApiClient(http), new Session(), "staff");
    var reader = new StaffReviewReaderPage(access, notes ? Target : null);
    await reader.LoadMoreAsync();
    Assert.Equal(empty, Assert.Single(Labels(reader)));
    Assert.Empty(VisualTreeElements.Descendants<Button>(reader));
  }

  [Fact]
  public async Task PassiveSignOutRemovesVisibleNotesWithoutAnotherClick()
  {
    Prepare();
    using var locale = UiCopy.PushLocalization(UiLocalization.English);
    using var handler = new RecordingHandler(Notes());
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var session = new Session();
    var reader = new ReaderPage(new StaffReviewAccess(new VouchaApiClient(http), session, "staff"));
    reader.Appear();
    await PageTestWait.WaitUntilAsync(() => Labels(reader).Contains("Observed repeated spam.", StringComparer.Ordinal));
    await session.SignOutAsync(TestContext.Current.CancellationToken);
    Assert.Empty(Labels(reader));
    Assert.Empty(VisualTreeElements.Descendants<Button>(reader));
    Assert.Single(handler.Requests);
    reader.Disappear();
    Assert.Equal(0, session.Subscriptions);
  }

  private sealed class ReaderPage(StaffReviewAccess access) : StaffReviewReaderPage(access, Target)
  {
    public void Appear() => OnAppearing();
    public void Disappear() => OnDisappearing();
  }

  [Fact]
  public async Task NonStaffAndChangedSessionsCannotUseStaffLinks()
  {
    Prepare();
    using var locale = UiCopy.PushLocalization(UiLocalization.English);
    using var model = new ModerationReportsViewModel(new Reports(), new NavigationViewer(true, ["administrator"], IdentityId: "staff"));
    await model.SetFiltersAsync(ModerationReportStatus.Reviewed, ModerationReportsMode.Flat,
        ModerationReportSort.CreatedAtDesc, TestContext.Current.CancellationToken);
    var session = new Session();
    using var handler = new RecordingHandler(Notes());
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var page = new ModerationReportsPage(model, new VouchaApiClient(http), session);
    var navigation = new NavigationPage(page);
    var notes = ButtonFor(page, "report-moderator-notes");
    var queue = ButtonFor(page, "copyright-staydown-matches");
    notes.SendClicked();
    var reader = Assert.IsType<StaffReviewReaderPage>(navigation.Navigation.NavigationStack.Last());
    await reader.LoadMoreAsync();
    Assert.Contains("Observed repeated spam.", Labels(reader));
    session.Current = new(new User("staff", "name", Roles: ["user"]));
    reader.OnSessionChanged(session, new SessionChangedEventArgs(session.Current));
    Assert.Empty(Labels(reader));
    notes.SendClicked();
    queue.SendClicked();
    Assert.Equal(2, navigation.Navigation.NavigationStack.Count);
    Assert.Single(handler.Requests);
    var blocked = new ModerationReportsPage(model, new VouchaApiClient(http), session);
    Assert.False(ButtonFor(blocked, "copyright-staydown-matches").IsVisible);
    Assert.DoesNotContain(VisualTreeElements.Descendants<Button>(blocked), b => b.AutomationId == "report-moderator-notes");
  }

  private static string Notes()
  {
    var data = JsonNode.Parse(ApiFixtureLoader.LoadResponse("native.moderation.mod-notes.default"))!;
    data["notes"]![0]!["author_username"] = null;
    data["notes"]![1]!["author_username"] = "former-handle";
    data["page_info"]!["has_next_page"] = true;
    return data.ToJsonString();
  }

  private static string Notices()
  {
    var data = JsonNode.Parse(ApiFixtureLoader.LoadResponse("web.copyright.staff-queue.default"))!;
    var notice = data["copyright_notices"]![1]!;
    notice["staydown_matches"]![0]!["uploaded_by_username"] = null;
    notice["staydown_matches"]![1]!["uploaded_by_username"] = "former-handle";
    notice["id"] = "notice-one";
    var matches = notice["staydown_matches"]!.AsArray();
    matches[0]!["image_id"] = "first-image";
    var second = matches[0]!.DeepClone();
    second["id"] = "another-match";
    second["image_id"] = "second-image";
    matches.Add(second);
    notice["staydown_matches_has_more"] = true;
    notice["claimant"]!["contact"] = "private@example.test";
    notice["work_description"] = "private material";
    return data.ToJsonString();
  }

  private static void Prepare()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    var app = new Application();
    foreach (var key in UiMessageKey.All) app.Resources[key.Value] = UiLocalization.English.Localize(key);
  }

  private static Button ButtonFor(Page page, string id) =>
      Assert.Single(VisualTreeElements.Descendants<Button>(page), button => button.AutomationId == id);

  private static string?[] Labels(Page page) => VisualTreeElements.Descendants<Label>(page).Select(label => label.Text).ToArray();

  private sealed class Session : ISessionStore
  {
    public SessionSnapshot Current { get; set; } = new(new User("staff", "name", Roles: ["moderator"]));
    public event EventHandler<SessionChangedEventArgs>? SessionChanged;
    public int Subscriptions => SessionChanged?.GetInvocationList().Length ?? 0;
    public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task SignOutAsync(CancellationToken cancellationToken = default)
    {
      Current = SessionSnapshot.Anonymous;
      SessionChanged?.Invoke(this, new SessionChangedEventArgs(Current));
      return Task.CompletedTask;
    }
  }

  private sealed class Reports : ReviewQueueModerationServiceStub
  {
    public override Task<StaffFlatModerationReportsResponse> FetchStaffReportsAsync(string? status = "pending",
        string? sort = null, string? after = null, int limit = 25, CancellationToken cancellationToken = default)
    {
      var response = JsonSerializer.Deserialize<StaffFlatModerationReportsResponse>(
          ApiFixtureLoader.LoadResponse("native.moderation.reports.default"), VouchaApiJson.Options)!;
      return Task.FromResult(response with
      {
        Reports = [response.Reports[0] with { EntityType = "user", EntityId = Target }],
      });
    }
  }
}
