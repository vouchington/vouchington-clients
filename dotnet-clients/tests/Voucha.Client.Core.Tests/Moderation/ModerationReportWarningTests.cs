using System.Net;
using System.Text.Json.Nodes;
using Voucha.Client.Core.Api;
using Xunit;
using Voucha.Client.Core.Moderation;
using Voucha.Client.Core.Navigation;
using Voucha.Client.Core.Tests.Api;

namespace Voucha.Client.Core.Tests.Moderation;

public sealed class ModerationReportWarningTests
{
  [Fact]
  public async Task WarnsAReportWithNoTargetUserAndRemovesItOnce()
  {
    var handler = new RecordingHandler([Reports("post"), NullIdReply()]);
    var viewModel = await LoadAsync(handler);
    var token = TestContext.Current.CancellationToken;

    Assert.True(await viewModel.IssueWarningAsync("warn", "Spam", null, token));
    Assert.False(await viewModel.IssueWarningAsync("warn", "Spam", null, token));

    Assert.Null(viewModel.FindStaffReport("warn"));
    Assert.Equal(2, handler.Requests.Count);
    Assert.Equal("""{"reason":"Spam","resolveReport":true,"reportId":"warn"}""", handler.Requests[1].Body);
  }

  [Fact]
  public async Task AFailedWarningKeepsTheTextAndTheReportUntilItSucceeds()
  {
    var handler = new RecordingHandler([
      Reports("post"),
      new RecordedResponse("{}", HttpStatusCode.InternalServerError),
      NullIdReply(),
    ]);
    var viewModel = await LoadAsync(handler);
    var token = TestContext.Current.CancellationToken;

    Assert.False(await viewModel.IssueWarningAsync("warn", "Spam", "Stop.", token));

    Assert.NotNull(viewModel.FindStaffReport("warn"));
    Assert.Equal(("Spam", "Stop."), viewModel.FailedWarning("warn"));

    Assert.True(await viewModel.IssueWarningAsync("warn", "Spam", "Stop.", token));

    Assert.Null(viewModel.FindStaffReport("warn"));
    Assert.Null(viewModel.FailedWarning("warn"));
  }

  [Fact]
  public async Task OffersNoWarningWhereNobodyCanBeWarned()
  {
    var viewModel = await LoadAsync(new RecordingHandler([Reports("rss_feed_item")]));

    Assert.False(viewModel.CanIssueWarning(viewModel.FindStaffReport("warn")));
  }

  /// <summary>One pending staff report that does not name a target user.</summary>
  private static RecordedResponse Reports(string entityType)
  {
    var root = JsonNode.Parse(ApiFixtureLoader.LoadResponse("native.moderation.reports.default"))!.AsObject();
    var report = root["results"]![0]!.DeepClone().AsObject();
    report["id"] = "warn";
    report["entity_type"] = entityType;
    report["target_user_id"] = null;
    root["results"] = new JsonArray(report);
    root["page_info"] = new JsonObject { ["end_cursor"] = null, ["has_next_page"] = false };
    return new(root.ToJsonString());
  }

  private static RecordedResponse NullIdReply()
  {
    var root = JsonNode.Parse(ApiFixtureLoader.LoadResponse("native.moderation.admin-warning.report"))!.AsObject();
    var warning = root["warning"]!.AsObject();
    warning["user_id"] = null;
    warning["case_id"] = null;
    warning["report_id"] = null;
    return new(root.ToJsonString(), HttpStatusCode.Created);
  }

  private static async Task<ModerationReportsViewModel> LoadAsync(RecordingHandler handler)
  {
    var viewModel = new ModerationReportsViewModel(
        new ApiModerationService(new VouchaApiClient(
            new HttpClient(handler) { BaseAddress = new Uri("https://api.test") })),
        new NavigationViewer(true, ["moderator"]));
    await viewModel.SetFiltersAsync(
        ModerationReportStatus.Pending, ModerationReportsMode.Flat,
        ModerationReportSort.Severity, TestContext.Current.CancellationToken);
    return viewModel;
  }
}
