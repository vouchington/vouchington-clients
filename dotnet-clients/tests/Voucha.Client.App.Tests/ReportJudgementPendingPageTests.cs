using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App;
using Voucha.Client.App.Controls;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Moderation;
using Voucha.Client.Core.Navigation;
using Voucha.Client.Core.Tests.Api;
using Voucha.Client.Core.Tests.Moderation;
using Xunit;

namespace Voucha.Client.App.Tests;

[Collection(MauiPageTestCollection.Name)]
public sealed class ReportJudgementPendingPageTests
{
  [Theory]
  [InlineData(false, "Unnamed user")]
  [InlineData(true, "Deleted user")]
  public async Task StaffReportDistinguishesUnnamedAndDeletedPeople(bool deleted, string name)
  {
    var service = new Service(deleted: deleted);
    using var model = new ModerationReportsViewModel(service, new NavigationViewer(true, ["administrator"]));
    await model.SetFiltersAsync(ModerationReportStatus.Reviewed, ModerationReportsMode.Flat,
        ModerationReportSort.CreatedAtDesc, TestContext.Current.CancellationToken);
    using var scope = UiCopy.PushLocalization(UiLocalization.English);
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    _ = new Application();
    foreach (var key in UiMessageKey.All)
      Application.Current!.Resources[key.Value] = UiLocalization.English.Localize(key);
    var page = new ModerationReportsPage(model);
    var labels = VisualTreeElements.Descendants<Label>(page).Select(label => label.Text).ToArray();
    Assert.Single(labels, text => text?.Contains("3 reports on this target in this view", StringComparison.Ordinal) == true);
    Assert.Contains($"Reporter: {name}", labels);
    Assert.Contains($"Resolved by {name}", labels);
    Assert.Contains(labels, text => text?.EndsWith($"source {name}", StringComparison.Ordinal) == true);
  }

  [Theory]
  [InlineData("ar", "fr", "ar", FlowDirection.RightToLeft)]
  [InlineData(null, "fr-CA", "fr", FlowDirection.LeftToRight)]
  [InlineData(null, null, null, FlowDirection.MatchParent)]
  public async Task ReportRendersExcerptWithItsOwnLanguageEvenWithoutTitle(
      string? declared, string? detected, string? expected, FlowDirection direction)
  {
    var service = new Service(preview: new AuthoredContentPreview("**plain**", true, declared, detected));
    using var model = new ModerationReportsViewModel(service, new NavigationViewer(true, ["administrator"]));
    await model.SetFiltersAsync(ModerationReportStatus.Pending, ModerationReportsMode.Flat,
        ModerationReportSort.CreatedAtDesc, TestContext.Current.CancellationToken);
    using var scope = UiCopy.PushLocalization(UiLocalization.English);
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    var app = new ReportApplication();
    ((Microsoft.Maui.IApplication)app).CreateWindow(null!);
    foreach (var key in UiMessageKey.All)
      Application.Current!.Resources[key.Value] = UiLocalization.English.Localize(key);
    var page = new ModerationReportsPage(model);
    Assert.Contains(VisualTreeElements.Descendants<AuthoredLabel>(page), label =>
        label.Text == "**plain**" && label.LanguageTag == expected && label.FlowDirection == direction);
    var open = UiLocalization.English.Localize(UiMessageKey.NativeDotnetModerationRebasedOpenTarget);
    Assert.Single(Buttons(page, open)).SendClicked();
    Assert.Equal("/discussion/thread/comment/456", Assert.IsType<AppShell>(Shell.Current).LastOpenedPath);
  }

  private sealed class ReportApplication : Application
  {
    protected override Window CreateWindow(Microsoft.Maui.IActivationState? activationState) => new(new AppShell());
  }

  [Fact]
  public async Task ModeratorFilterReloadsClusteredReportsAndKeepsTheScopeOnFailure()
  {
    var payload = JsonNode.Parse(ApiFixtureLoader.LoadResponse("native.moderation.reports.clustered.default"))!;
    payload["results"]![0]!["about_community_moderator"] = true;
    var ok = new RecordedResponse(payload.ToJsonString());
    using var handler = new RecordingHandler([ok, new RecordedResponse("{}", System.Net.HttpStatusCode.Forbidden), ok]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var model = new ModerationReportsViewModel(new ApiModerationService(new VouchaApiClient(http)),
        new NavigationViewer(true, ["administrator"]));
    using var scope = UiCopy.PushLocalization(UiLocalization.English);
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    _ = new Application();
    foreach (var key in UiMessageKey.All)
      Application.Current!.Resources[key.Value] = UiLocalization.English.Localize(key);
    var page = new ModerationReportsPage(model);
    await page.ReloadAsync();
    var summaries = VisualTreeElements.Descendants<Label>(page).Select(label => label.Text).ToArray();
    Assert.Contains("2 reports · 2 reporters", summaries);
    Assert.DoesNotContain(summaries, summary => summary?.Contains("on this target", StringComparison.Ordinal) == true);
    Assert.Contains(VisualTreeElements.Descendants<Label>(page), label => label.Text == "About community moderator");
    Buttons(page, "Only reports about community moderators").Single().SendClicked();
    await PageTestWait.WaitUntilAsync(() => model.HasError);
    Assert.Equal(ModerationReportsMode.Grouped, model.Mode);
    Assert.Empty(model.Clusters);
    Assert.Equal(2, handler.Requests.Count);
    Assert.Contains("about_community_moderator=true", handler.Requests[1].PathAndQuery);
    Assert.DoesNotContain("after=", handler.Requests[1].PathAndQuery);
    Buttons(page, "Show all reports").Single().SendClicked();
    await PageTestWait.WaitUntilAsync(() => model.Clusters.Count > 0);
    Assert.DoesNotContain("about_community_moderator", handler.Requests[2].PathAndQuery);
  }

  [Fact]
  public async Task AdmittedRunRendersPendingRefreshAndDisablesDuplicateAdmission()
  {
    var service = new Service();
    var model = new ModerationReportsViewModel(service, new NavigationViewer(true, ["administrator"]),
        judgementRunReads: 1, judgementRunDelay: _ => Task.CompletedTask);
    await model.SetFiltersAsync(ModerationReportStatus.Pending, ModerationReportsMode.Flat,
        ModerationReportSort.CreatedAtDesc, TestContext.Current.CancellationToken);
    UiCopy.UseLocalization(UiLocalization.English);
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    _ = new Application();
    foreach (var key in UiMessageKey.All)
      Application.Current!.Resources[key.Value] = UiLocalization.English.Localize(key);
    var page = new ModerationReportsPage(model);
    var rerun = Buttons(page, "Re-run judgement").First();
    rerun.SendClicked();
    await PageTestWait.WaitUntilAsync(() => service.Reads == 1 && !model.IsQueueMutationRunning);
    Assert.False(Buttons(page, "Re-run judgement").First().IsEnabled);
    Assert.Contains(VisualTreeElements.Descendants<Label>(page), label => label.Text == "Pending");
    var refresh = Buttons(page, "Refresh").Single();
    Assert.True(refresh.IsEnabled);
    refresh.SendClicked();
    await PageTestWait.WaitUntilAsync(() => service.Reads == 2 && !model.IsQueueMutationRunning);
    Assert.Equal(1, service.Posts);
    Assert.True(model.IsJudgementPending(service.ReportId));
  }

  [Fact]
  public async Task SavedJudgementRendersExactPublicAndStaffText()
  {
    var service = new Service(success: true);
    var model = new ModerationReportsViewModel(service, new NavigationViewer(true, ["administrator"]),
        judgementRunReads: 1, judgementRunDelay: _ => Task.CompletedTask);
    await model.SetFiltersAsync(ModerationReportStatus.Pending, ModerationReportsMode.Flat,
        ModerationReportSort.CreatedAtDesc, TestContext.Current.CancellationToken);
    UiCopy.UseLocalization(UiLocalization.English);
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    _ = new Application();
    foreach (var key in UiMessageKey.All)
      Application.Current!.Resources[key.Value] = UiLocalization.English.Localize(key);
    var page = new ModerationReportsPage(model);

    Buttons(page, "Re-run judgement").First().SendClicked();
    await PageTestWait.WaitUntilAsync(() => service.Reads == 1 && !model.IsQueueMutationRunning);

    Assert.False(model.IsJudgementPending(service.ReportId));
    var labels = VisualTreeElements.Descendants<Label>(page).Select(label => label.Text).ToArray();
    Assert.Contains(labels, text => text is not null && text.Contains(service.Saved.PublicResponse, StringComparison.Ordinal));
    Assert.Contains(labels, text => text is not null && text.Contains(service.Saved.InternalResponse, StringComparison.Ordinal));
  }

  [Fact]
  public async Task DisappearingPageDoesNotConsumeTheHeldSavedJudgement()
  {
    var cancellation = TestContext.Current.CancellationToken;
    var service = new Service(success: true, holdDetail: true);
    using var model = new ModerationReportsViewModel(service, new NavigationViewer(true, ["administrator"]),
        judgementRunReads: 1, judgementRunDelay: _ => Task.CompletedTask);
    await model.SetFiltersAsync(ModerationReportStatus.Pending, ModerationReportsMode.Flat,
        ModerationReportSort.CreatedAtDesc, cancellation);
    UiCopy.UseLocalization(UiLocalization.English);
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    _ = new Application();
    foreach (var key in UiMessageKey.All)
      Application.Current!.Resources[key.Value] = UiLocalization.English.Localize(key);
    var page = new ModerationReportsPage(model);

    var clickFinished = ClickAndWaitForRenderAsync(Buttons(page, "Re-run judgement").First());
    await service.DetailRequested.Task.WaitAsync(TimeSpan.FromSeconds(5), cancellation);
    typeof(ModerationReportsPage).GetMethod("OnDisappearing", BindingFlags.Instance | BindingFlags.NonPublic)!
        .Invoke(page, null);
    service.ReleaseDetail();
    await clickFinished.WaitAsync(TimeSpan.FromSeconds(5), cancellation);
    Assert.False(model.IsQueueMutationRunning);

    Assert.True(model.IsJudgementPending(service.ReportId));
    Assert.Null(model.CurrentJudgement(service.ReportId));
    Buttons(page, "Refresh").Single().SendClicked();
    await PageTestWait.WaitUntilAsync(() => !model.IsJudgementPending(service.ReportId));
    Assert.Equal(1, service.Posts);
  }

  [Fact]
  public async Task DisappearingDuringPostStillRecordsTheRunForRefresh()
  {
    var cancellation = TestContext.Current.CancellationToken;
    var service = new Service(success: true, holdAdmission: true);
    using var model = new ModerationReportsViewModel(service, new NavigationViewer(true, ["administrator"]),
        judgementRunReads: 1, judgementRunDelay: _ => Task.CompletedTask);
    await model.SetFiltersAsync(ModerationReportStatus.Pending, ModerationReportsMode.Flat,
        ModerationReportSort.CreatedAtDesc, cancellation);
    UiCopy.UseLocalization(UiLocalization.English);
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    _ = new Application();
    foreach (var key in UiMessageKey.All)
      Application.Current!.Resources[key.Value] = UiLocalization.English.Localize(key);
    var page = new ModerationReportsPage(model);
    var clickFinished = ClickAndWaitForRenderAsync(Buttons(page, "Re-run judgement").First());
    await service.AdmissionRequested.Task.WaitAsync(TimeSpan.FromSeconds(5), cancellation);
    typeof(ModerationReportsPage).GetMethod("OnDisappearing", BindingFlags.Instance | BindingFlags.NonPublic)!
        .Invoke(page, null);
    service.ReleaseAdmission();
    await clickFinished.WaitAsync(TimeSpan.FromSeconds(5), cancellation);

    Assert.True(model.IsJudgementPending(service.ReportId));
    Assert.Equal(0, service.Reads);
    var refresh = Buttons(page, "Refresh").Single();
    Assert.True(refresh.IsEnabled);
    refresh.SendClicked();
    await PageTestWait.WaitUntilAsync(() => !model.IsJudgementPending(service.ReportId));
    Assert.Equal(1, service.Posts);
    Assert.Equal(1, service.Reads);
  }

  private static Task ClickAndWaitForRenderAsync(Button rerun)
  {
    var clickFinished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    // The click handler re-enables the original button after its final render.
    rerun.PropertyChanged += (_, args) =>
    {
      if (args.PropertyName == nameof(rerun.IsEnabled) && rerun.IsEnabled)
        clickFinished.TrySetResult();
    };

    rerun.SendClicked();
    return clickFinished.Task;
  }

  private static IEnumerable<Button> Buttons(Page page, string text) =>
      VisualTreeElements.Descendants<Button>(page).Where(button => button.Text == text);

  private sealed class Service : ReviewQueueModerationServiceStub
  {
    private readonly StaffFlatModerationReportsResponse reports;
    private readonly bool success;
    private readonly ModerationReportDetailResponse detail;
    private readonly TaskCompletionSource<ModerationReportDetailResponse>? heldDetail;
    private readonly TaskCompletionSource<ModerationReportJudgementResponse>? heldAdmission;
    public TaskCompletionSource DetailRequested { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource AdmissionRequested { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public ModerationReportDetailJudgement Saved => detail.Judgement!;

    public Service(bool success = false, bool holdDetail = false, bool holdAdmission = false, bool? deleted = null, AuthoredContentPreview? preview = null)
    {
      this.success = success;
      if (holdDetail) heldDetail = new(TaskCreationOptions.RunContinuationsAsynchronously);
      if (holdAdmission) heldAdmission = new(TaskCreationOptions.RunContinuationsAsynchronously);
      var saved = JsonNode.Parse(ApiFixtureLoader.LoadResponse("native.moderation.report-detail.saved"))!;
      var run = JsonNode.Parse(ApiFixtureLoader.LoadResponse("native.moderation.report-judgement-run.succeeded"))!;
      saved["judgement"]!["id"] = run["judgement_id"]!.GetValue<string>();
      detail = JsonSerializer.Deserialize<ModerationReportDetailResponse>(saved.ToJsonString(), VouchaApiJson.Options)!;
      var list = JsonNode.Parse(ApiFixtureLoader.LoadResponse("native.moderation.reports.default"))!;
      list["results"]![0]!["entity_id"] = detail.Report.EntityId;
      list["results"]![0]!["entity_type"] = detail.Report.EntityType;
      if (preview is not null)
      {
        list["results"]![0]!["target_path"] = "/discussion/thread/comment/456";
        list["results"]![0]!["target_available"] = true;
        list["results"]![0]!["target_content"] = JsonSerializer.SerializeToNode(
            new AuthoredContentText("comment", "", "en") { Preview = preview }, VouchaApiJson.Options);
      }
      if (deleted is bool isDeleted)
      {
        var report = list["results"]![0]!;
        report["status"] = "reviewed";
        report["resolved_by_id"] = "resolver";
        report["reviewed_at"] = "2026-06-02T12:00:00Z";
        foreach (var role in new[] { "reporter", "resolver" })
        {
          report[role + "_display_name"] = null;
          report[role + "_username"] = null;
          report[role + "_is_deleted"] = isDeleted;
        }
        report["community_ban_evasion"] = JsonSerializer.SerializeToNode(
            new CommunityBanEvasionContext("community", "example", "source", null, 0.85,
                DateTimeOffset.UnixEpoch, SourceIsDeleted: isDeleted), VouchaApiJson.Options);
      }
      reports = JsonSerializer.Deserialize<StaffFlatModerationReportsResponse>(list.ToJsonString(), VouchaApiJson.Options)!;
    }
    public string ReportId => reports.Reports[0].Id;
    public int Posts { get; private set; }
    public int Reads { get; private set; }
    public override Task<StaffFlatModerationReportsResponse> FetchStaffReportsAsync(string? status = "pending", string? sort = null,
        string? after = null, int limit = 25, CancellationToken cancellationToken = default) => Task.FromResult(reports);
    public override Task<ModerationReportDetailResponse> GetReportAsync(string reportId, CancellationToken cancellationToken = default)
    {
      DetailRequested.TrySetResult();
      return heldDetail?.Task ?? Task.FromResult(detail);
    }
    public void ReleaseDetail() => heldDetail?.TrySetResult(detail);
    public override Task<ModerationReportJudgementResponse> RerunReportJudgementAsync(string reportId, CancellationToken cancellationToken = default)
    {
      Posts++;
      AdmissionRequested.TrySetResult();
      return heldAdmission?.Task.WaitAsync(cancellationToken) ?? Task.FromResult(Admission());
    }
    public void ReleaseAdmission() => heldAdmission?.TrySetResult(Admission());
    private static ModerationReportJudgementResponse Admission() => JsonSerializer.Deserialize<ModerationReportJudgementResponse>(
        ApiFixtureLoader.LoadResponse("native.moderation.report-judgement.default"), VouchaApiJson.Options)!;
    public override Task<ModerationReportJudgementRunResponse> GetReportJudgementRunAsync(string reportId, string runId,
        CancellationToken cancellationToken = default)
    {
      Reads++;
      return Task.FromResult(JsonSerializer.Deserialize<ModerationReportJudgementRunResponse>(
          ApiFixtureLoader.LoadResponse(success ? "native.moderation.report-judgement-run.succeeded" :
              "native.moderation.report-judgement-run.pending"), VouchaApiJson.Options)!);
    }
  }
}
