using Voucha.Client.Core.Api;
using Voucha.Client.Core.Moderation;
using Xunit;

namespace Voucha.Client.Core.Tests.Moderation;

public sealed partial class ModerationReportsViewModelTests
{
  [Fact]
  public async Task ModeratorFilterPersistsAcrossPagesAndClearsInFlatMode()
  {
    var handler = Handler(
        Fixture("native.moderation.reports.clustered.default"),
        Fixture("native.moderation.reports.clustered.page-2"),
        Fixture("native.moderation.reports.default"));
    using var model = ViewModel(handler, "moderator");
    var token = TestContext.Current.CancellationToken;
    await model.ToggleModeratorFilterAsync(token);
    await model.LoadMoreAsync(token);
    Assert.Equal(2, handler.Requests.Count);
    Assert.All(handler.Requests, request => Assert.Contains("about_community_moderator=true", request.PathAndQuery));
    Assert.Contains("after=", handler.Requests[1].PathAndQuery);
    await model.SetFiltersAsync(ModerationReportStatus.Pending, ModerationReportsMode.Flat,
        ModerationReportSort.Severity, token);
    Assert.False(model.AboutCommunityModerator);
    Assert.DoesNotContain("about_community_moderator", handler.Requests[2].PathAndQuery);
    await model.ToggleModeratorFilterAsync(token);
    Assert.Equal(3, handler.Requests.Count);
  }

  [Fact]
  public async Task DismissRefreshesOnlyModeratorReports()
  {
    const string report = "00000000-0000-7000-8100-000000000101";
    var handler = Handler(
        Fixture("native.moderation.reports.clustered.default"),
        Fixture("native.moderation.report-resolution.reviewed"),
        Fixture("native.moderation.reports.clustered.page-2"));
    using var model = ViewModel(handler, "administrator");
    var token = TestContext.Current.CancellationToken;
    await model.ToggleModeratorFilterAsync(token);
    Assert.True(await model.DismissAsync(report, token));
    Assert.Equal(3, handler.Requests.Count);
    Assert.Equal("/api/v1/reports/" + report, handler.Requests[1].PathAndQuery);
    var refresh = handler.Requests[2].PathAndQuery;
    Assert.Contains("cluster=entity", refresh, StringComparison.Ordinal);
    Assert.Contains("about_community_moderator=true", refresh, StringComparison.Ordinal);
    Assert.Null(model.FindStaffReport(report));
  }
}
