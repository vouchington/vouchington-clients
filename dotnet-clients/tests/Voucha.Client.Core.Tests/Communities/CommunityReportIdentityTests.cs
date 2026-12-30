using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Communities;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Tests.Api;
using Xunit;
using static Voucha.Client.Core.Tests.Communities.CommunityDetailViewModelCoverageFixtures;

namespace Voucha.Client.Core.Tests.Communities;

public sealed class CommunityReportIdentityTests
{
  [Fact]
  public async Task AccountLabelsUseTheCurrentLocaleAndLateReportsCannotRestoreStaffDetails()
  {
    var service = new ScriptedCommunitiesService();
    SeedLoadResponseSet(service, CreateDetailResponse(true, false, membershipRole: "moderator"));
    var queue = JsonSerializer.Deserialize<CommunityModerationQueueResponse>(
        ApiFixtureLoader.LoadResponse("web.communities.moderation-queue.default"), VouchaApiJson.Options)!;
    var report = queue.Entries.Single() with
    {
      ReporterIsDeleted = false,
      ReporterDisplayName = "  Taylor  ",
      ResolverIsDeleted = true,
      ResolverUsername = "former-resolver",
      CommunityBanEvasion = JsonSerializer.SerializeToElement(new
      {
        source_is_deleted = false,
        community_slug = "builders",
        score = 0.125m,
      }),
    };
    service.ModerationQueueResponses.Enqueue(queue with { Entries = [report] });
    var pending = new CommunityPendingReport("pending", Reason: "Spam", ReporterIsDeleted: false,
        ReporterUsername: "  reader  ", CommunityBanEvasion: JsonSerializer.SerializeToElement(new { community_slug = "builders" }));
    service.PendingReportResponses.Enqueue(new([pending], new PageInfo("next", true, null)));
    using var locale = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    var localization = new UiLocalization(locale);
    var session = new StaffSession();
    using var model = new CommunityDetailViewModel(service, session, localization, locale);
    await model.LoadSurfaceAsync("community-1", CommunityDetailSurfaceSection.Moderation, TestContext.Current.CancellationToken);
    var summary = Assert.Single(model.Moderation, item => item.Id == report.Id);
    Assert.Contains("Reporter: Taylor", summary.Detail, StringComparison.Ordinal);
    Assert.Contains("Resolved by Deleted user", summary.Detail, StringComparison.Ordinal);
    Assert.DoesNotContain("former-resolver", summary.Detail, StringComparison.Ordinal);
    Assert.Contains("source Unnamed user", summary.Detail, StringComparison.Ordinal);
    Assert.Contains("12.5%", summary.Detail, StringComparison.Ordinal);
    Assert.Equal($"Spam{Environment.NewLine}Reporter: reader", Assert.Single(model.PendingReportRows).Detail);

    locale.ApplySavedLocale("es");
    Assert.Contains(localization.Localize(UiMessageKey.SharedUserDeletedUser), summary.Detail, StringComparison.Ordinal);
    Assert.Contains(localization.FormatPercent(0.125m), summary.Detail, StringComparison.Ordinal);
    var response = new TaskCompletionSource<CommunityPendingReportsResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
    service.PendingReportRequests.Enqueue(_ => response.Task);
    var load = model.LoadMorePendingReportsAsync(TestContext.Current.CancellationToken);
    Assert.True(model.IsLoadingMorePendingReports);
    var revision = model.ModerationAccessRevision;
    session.RemoveStaffRole();
    Assert.NotEqual(revision, model.ModerationAccessRevision);
    Assert.Empty(model.ModerationRows);
    Assert.Empty(model.Moderation);
    Assert.Empty(model.PendingReportRows);
    response.SetResult(new([pending with { Id = "late" }], new PageInfo(null, false, null)));
    await load;
    Assert.Empty(model.PendingReportRows);
  }

  private sealed class StaffSession : ISessionStore
  {
    public event EventHandler<SessionChangedEventArgs>? SessionChanged;
    public SessionSnapshot Current { get; private set; } = new(new User("viewer", "viewer", Roles: ["moderator"]));
    public void RemoveStaffRole()
    {
      Current = new(new User("viewer", "viewer", Roles: []));
      SessionChanged?.Invoke(this, new SessionChangedEventArgs(Current));
    }

    public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task SignOutAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
  }
}
