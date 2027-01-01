using System.Reflection;
using System.Text.Json.Nodes;
using Microsoft.Maui.Controls;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Communities;
using Voucha.Client.Core.Localization;
using Xunit;

namespace Voucha.Client.App.Tests;

public sealed partial class CommunityModerationLabelActionsTests
{
  [Theory]
  [InlineData("administrator", false, "Unnamed user", "Deleted user")]
  [InlineData("moderator", true, "Deleted user", "Unnamed user")]
  [InlineData("member", false, null, null)]
  public async Task OnlyStaffSeeQueueAndPendingReportIdentities(string role, bool deleted, string? name, string? resolver)
  {
    using var handler = new FixtureHandler { Deleted = deleted };
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var session = new Session { Roles = [role] };
    using var locale = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    var localization = new UiLocalization(locale);
    using var model = new CommunityDetailViewModel(new ApiCommunitiesService(new VouchaApiClient(http)), session, localization, locale);
    var page = await LoadModerationPageAsync(model, session);
    var list = VisualTreeElements.Descendants<CollectionView>(page)
        .Single(view => view.ItemsSource is IReadOnlyList<CommunityModerationRow> { Count: > 0 });
    var template = Assert.IsType<VerticalStackLayout>(list.ItemTemplate.CreateContent());
    template.BindingContext = model.PendingReportRows[0];
    Assert.Equal(name is not null, VisualTreeElements.Descendants<Label>(template)
        .Any(label => label.IsVisible && label.Text == "<b>مرحبا</b>"));
    var detail = Assert.Single(VisualTreeElements.Descendants<Label>(template),
        label => label.IsVisible && label.Text?.StartsWith("Report reason", StringComparison.Ordinal) == true);
    var row = Assert.Single(model.ModerationRows);
    var summary = Assert.Single(model.Moderation, item => item.Id == row.Id);
    foreach (var text in new[] { detail.Text, summary.Detail })
    {
      Assert.NotNull(text);
      Assert.DoesNotContain("Former", text, StringComparison.Ordinal);
      if (name is null)
      {
        Assert.Equal("Report reason", text);
        continue;
      }
      Assert.Contains($"Reporter: {name}", text, StringComparison.Ordinal);
      Assert.Contains($"Resolved by {resolver}", text, StringComparison.Ordinal);
      Assert.Contains($"source {name}", text, StringComparison.Ordinal);
    }
    if (name is null) return;
    var queue = VisualTreeElements.Descendants<CollectionView>(page)
        .Single(view => view.ItemsSource is IReadOnlyList<CommunitySummaryRow> rows && rows.Any(item => item.Id == row.Id));
    var previous = queue.ItemsSource;
    var pending = list.ItemsSource;
    locale.ApplySavedLocale("es");
    Assert.NotSame(pending, list.ItemsSource);
    Assert.NotSame(previous, queue.ItemsSource);
    template.BindingContext = Assert.IsAssignableFrom<IReadOnlyList<CommunityModerationRow>>(list.ItemsSource)[0];
    var translated = localization.Format(UiMessageKey.NativeSwiftModerationReportsReporter,
        ("reporter", localization.Localize(deleted ? UiMessageKey.SharedUserDeletedUser : UiMessageKey.SharedUserUnnamedUser)));
    Assert.NotEqual($"Reporter: {name}", translated);
    Assert.Contains(translated, detail.Text, StringComparison.Ordinal);
    Assert.Contains(translated, summary.Detail, StringComparison.Ordinal);
    if (deleted)
    {
      await model.SelectSectionAsync(CommunityDetailSurfaceSection.Overview, TestContext.Current.CancellationToken);
      Assert.Empty(model.Moderation);
      Assert.Empty(model.ModerationRows);
    }
    session.SetRoles();
    Assert.Empty(model.PendingReportRows);
    Assert.Empty(model.ModerationRows);
    Assert.Empty(model.Moderation);
    Assert.Empty(Assert.IsAssignableFrom<IReadOnlyList<CommunityModerationRow>>(list.ItemsSource));
  }

  [Theory]
  [InlineData("administrator", "moderator")]
  [InlineData("member", "contributor")]
  public async Task VisibleQueueReloadsBothListsWhenTheSameViewerChangesRoles(string initial, string replacement)
  {
    using var handler = new FixtureHandler { Deleted = true };
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var session = new Session { Roles = [initial] };
    using var model = new CommunityDetailViewModel(new ApiCommunitiesService(new VouchaApiClient(http)), session);
    var page = await LoadModerationPageAsync(model, session);
    page.Slug = "test-community";
    void Lifecycle(string name) => typeof(CommunitySectionPage)
        .GetMethod(name, BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly)!.Invoke(page, null);
    var previous = model.ModerationRows;
    Lifecycle("OnAppearing");
    try
    {
      await PageTestWait.WaitUntilAsync(() => !ReferenceEquals(previous, model.ModerationRows) &&
          model.ModerationRows.Count != 0 && model.PendingReportRows.Count != 0 && model.Moderation.Count != 0);
      var queue = Assert.Single(model.ModerationRows);
      var pending = Assert.Single(model.PendingReportRows);
      session.SetRoles(replacement);
      await PageTestWait.WaitUntilAsync(() => model.ModerationRows.Count != 0 &&
          model.PendingReportRows.Count != 0 && model.Moderation.Count != 0);
      Assert.NotSame(queue, Assert.Single(model.ModerationRows));
      Assert.Equal(pending.Detail, Assert.Single(model.PendingReportRows).Detail);
      var summary = Assert.Single(model.Moderation, row => row.Id == queue.Id);
      Assert.Equal(queue.Detail, summary.Detail);
    }
    finally
    {
      Lifecycle("OnDisappearing");
    }
  }

  private static string WithIdentities(string body, bool deleted, bool pending)
  {
    var document = JsonNode.Parse(pending ? body : Fixture("web.communities.moderation-queue.default"))!;
    var report = document[pending ? "reports" : "entries"]![0]!;
    report["reason"] = "Report reason";
    report["reported_note"] = "<b>مرحبا</b>";
    report["automatic_judgement_enabled"] = true;
    report["reporter_is_deleted"] = deleted;
    report["reporter_display_name"] = deleted ? "Former reporter" : null;
    report["reporter_username"] = null;
    report["resolver_is_deleted"] = !deleted;
    report["resolver_display_name"] = deleted ? null : "Former resolver";
    report["resolver_username"] = null;
    report["community_ban_evasion"] = new JsonObject
    {
      ["community_id"] = "c1",
      ["community_slug"] = "builders",
      ["source_is_deleted"] = deleted,
      ["source_username"] = deleted ? "Former source" : null,
      ["score"] = 0.5,
    };
    return document.ToJsonString();
  }
}
