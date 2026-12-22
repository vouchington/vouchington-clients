using System.Net;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.ModerationIntegrity;
using Voucha.Client.Core.Navigation;
using Voucha.Client.Core.Support;
using Xunit;
using static Voucha.Client.Core.Tests.ModerationIntegrity.PenaltyReviewFixtures;

namespace Voucha.Client.Core.Tests.ModerationIntegrity;

public sealed class IntegrityPenaltyReviewViewModelTests
{
  private static readonly CancellationToken Token = TestContext.Current.CancellationToken;

  private static IIntegrityPenaltyReviewModel Make(
      PenaltyReviewTestService reviews, ModerationIntegrityTestService? service = null,
      NavigationViewer? viewer = null) =>
      new ReportIntegrityPenaltyReviewViewModel(
              service ?? new ModerationIntegrityTestService(), reviews, viewer ?? Admin);

  private static void QueueDue(PenaltyReviewTestService reviews, string suffix = "")
  {
    reviews.ReportDue.Enqueue(() => Task.FromResult(ReportDue(suffix)));
  }

  private static void QueueReview(
      PenaltyReviewTestService reviews, Exception? failure = null)
  {
      reviews.ReportReviews.Enqueue(() => failure is null
          ? Task.FromResult(ReportReviewed()) : Task.FromException<ReportAbusePenaltyResponse>(failure));
  }

  private static ModerationIntegrityTestService Exact(Func<Task<DateTimeOffset?>> reviewDue)
  {
    var service = new ModerationIntegrityTestService();
    service.FetchReportPenalty = async (_, _) => new(
        ReportReviewed().Penalty with { ReviewDueAt = await reviewDue(), ReviewedAt = null });
    return service;
  }

  [Fact]
  public async Task QueueLoadsBoundedPageContinuesWithCursorAndRefreshesFromStart()
  {
    var reviews = new PenaltyReviewTestService();
    QueueDue(reviews, ".page-1");
    QueueDue(reviews, ".page-2");
    QueueDue(reviews, ".page-1");
    var queue = Make(reviews);

    await queue.LoadAsync(Token);
    Assert.Single(queue.Rows);
    Assert.True(queue.HasMore);
    Assert.NotNull(queue.Rows[0].ReviewDueAt);
    await queue.LoadMoreAsync(Token);

    Assert.Equal(2, queue.Rows.Count);
    Assert.False(queue.HasMore);
    Assert.NotNull(reviews.DueCursors[1]);
    await queue.LoadMoreAsync(Token);
    Assert.Equal(2, reviews.DueCursors.Count);
    await queue.RefreshAsync(Token);
    Assert.Single(queue.Rows);
    Assert.Null(reviews.DueCursors[2]);
  }

  [Fact]
  public async Task EmptyAndLoadFailureStatesRetryByRefresh()
  {
    var reviews = new PenaltyReviewTestService();
    var failure = Http(HttpStatusCode.BadGateway);
      reviews.ReportDue.Enqueue(() => Task.FromException<ReportIntegrityPenaltiesResponse>(failure));
      reviews.ReportDue.Enqueue(() => Task.FromResult(new ReportIntegrityPenaltiesResponse(
          [], new PageInfo(null, false, null))));
    var queue = Make(reviews);

    await queue.LoadAsync(Token);
    Assert.Equal(LoadState.Error, queue.State);
    Assert.Equal("Could not load reviews due. Refresh to try again.", queue.ErrorMessage);
    await queue.RefreshAsync(Token);
    Assert.True(queue.IsEmpty);
    Assert.Null(queue.ErrorMessage);
  }

  [Fact]
  public async Task ConfirmAdoptsServerReviewDateAndCannotAdvanceTwice()
  {
    var reviews = new PenaltyReviewTestService();
    QueueDue(reviews);
    QueueReview(reviews);
    var queue = Make(reviews);
    await queue.LoadAsync(Token);
    var id = queue.Rows[0].Id;
    var due = queue.Rows[0].ReviewDueAt;

    await queue.ConfirmAsync(id, Token);
    await queue.ConfirmAsync(id, Token);

    Assert.Single(reviews.ReviewCalls);
    Assert.NotEqual(due, queue.Rows[0].ReviewDueAt);
    Assert.NotNull(queue.Rows[0].ReviewedAt);
    Assert.False(queue.CanConfirm(id));
    Assert.True(queue.CanRevoke(id));
  }

  [Fact]
  public async Task AmbiguousConfirmReconcilesCommittedReviewWithoutResubmitting()
  {
    var reviews = new PenaltyReviewTestService();
    QueueDue(reviews);
    QueueReview(reviews, Http(HttpStatusCode.ServiceUnavailable));
    var service = new ModerationIntegrityTestService
    {
      FetchReportPenalty = (_, _) => Task.FromResult(ReportReviewed()),
    };
    var queue = Make(reviews, service);
    await queue.LoadAsync(Token);
    var id = queue.Rows[0].Id;

    await queue.ConfirmAsync(id, Token);

    Assert.Single(reviews.ReviewCalls);
    Assert.False(queue.NeedsReconciliation(id));
    Assert.Null(queue.ActionError(id));
    Assert.False(queue.CanConfirm(id));
    Assert.NotNull(queue.Rows[0].ReviewedAt);
  }

  [Fact]
  public async Task UnreconciledAmbiguousConfirmBlocksResubmissionUntilServerShowsUnchangedPenalty()
  {
    var reviews = new PenaltyReviewTestService();
    QueueDue(reviews);
    QueueReview(reviews, new HttpRequestException("timeout"));
    QueueReview(reviews);
    var calls = 0;
    var unchanged = ReportDue().Results[0].ReviewDueAt;
    var service = Exact(() => ++calls == 1
        ? Task.FromException<DateTimeOffset?>(new HttpRequestException("still down"))
        : Task.FromResult(unchanged));
    var queue = Make(reviews, service);
    await queue.LoadAsync(Token);
    var id = queue.Rows[0].Id;

    await queue.ConfirmAsync(id, Token);
    Assert.True(queue.NeedsReconciliation(id));
    Assert.False(queue.CanConfirm(id));
    Assert.NotNull(queue.ActionError(id));
    await queue.ConfirmAsync(id, Token);
    Assert.Single(reviews.ReviewCalls);

    await queue.ReconcileAsync(id);
    Assert.False(queue.NeedsReconciliation(id));
    Assert.True(queue.CanConfirm(id));
    await queue.ConfirmAsync(id, Token);
    Assert.Equal(2, reviews.ReviewCalls.Count);
    Assert.False(queue.CanConfirm(id));
  }

  [Fact]
  public async Task RevokeRemovesPenaltyFromDueQueueAndReconcilesAmbiguousRevocation()
  {
    var reviews = new PenaltyReviewTestService();
    QueueDue(reviews);
    QueueDue(reviews);
    QueueDue(reviews);
    var revokedAt = DateTimeOffset.Parse("2026-10-24T12:00:00Z");
    var calls = 0;
    var service = new ModerationIntegrityTestService
    {
      RevokeReportPenalty = (_, _) => ++calls == 1
          ? Task.FromResult(new ReportAbusePenaltyResponse(ReportReviewed().Penalty with { RevokedAt = revokedAt }))
          : Task.FromException<ReportAbusePenaltyResponse>(Http(HttpStatusCode.InternalServerError)),
      FetchReportPenalty = (_, _) => Task.FromResult(
          new ReportAbusePenaltyResponse(ReportReviewed().Penalty with { RevokedAt = revokedAt })),
    };
    var queue = Make(reviews, service);
    await queue.LoadAsync(Token);
    var id = queue.Rows[0].Id;

    await queue.RevokeAsync(id, Token);
    Assert.Empty(queue.Rows);

    await queue.RefreshAsync(Token);
    Assert.Empty(queue.Rows);

    var again = Make(reviews, service);
    await again.LoadAsync(Token);
    Assert.Single(again.Rows);
    await again.RevokeAsync(id, Token);
    Assert.Equal(2, calls);
    Assert.Empty(again.Rows);
    Assert.False(again.NeedsReconciliation(id));
  }

  [Fact]
  public async Task AuthorizationLossRemovesActionsAndPlainFailuresKeepThem()
  {
    var reviews = new PenaltyReviewTestService();
    QueueDue(reviews);
    QueueReview(reviews, Http(HttpStatusCode.Conflict));
    QueueReview(reviews, Http(HttpStatusCode.Forbidden));
    var queue = Make(reviews);
    await queue.LoadAsync(Token);
    var id = queue.Rows[0].Id;

    await queue.ConfirmAsync(id, Token);
    Assert.NotNull(queue.ActionError(id));
    Assert.True(queue.CanConfirm(id));
    Assert.False(queue.NeedsReconciliation(id));

    await queue.ConfirmAsync(id, Token);
    Assert.False(queue.IsAuthorized);
    Assert.False(queue.CanConfirm(id));
    Assert.False(queue.CanRevoke(id));
    Assert.Contains("administrators", queue.ActionError(id), StringComparison.Ordinal);
    Assert.Contains("administrators", queue.ErrorMessage, StringComparison.Ordinal);
  }

  [Fact]
  public async Task ReconciliationUsesPreMutationBaselineAcrossRefreshThatClearsRows()
  {
    var reviews = new PenaltyReviewTestService();
    QueueDue(reviews);
    QueueReview(reviews, Http(HttpStatusCode.ServiceUnavailable));
    reviews.ReportDue.Enqueue(() => Task.FromResult(
        new ReportIntegrityPenaltiesResponse([], new PageInfo(null, false, null))));
    var calls = 0;
    var unchanged = ReportDue().Results[0].ReviewDueAt;
    var service = Exact(() => ++calls == 1
        ? Task.FromException<DateTimeOffset?>(new HttpRequestException("still down"))
        : Task.FromResult(unchanged));
    var queue = Make(reviews, service);
    await queue.LoadAsync(Token);
    var id = queue.Rows[0].Id;
    await queue.ConfirmAsync(id, Token);
    await queue.RefreshAsync(Token);
    Assert.Empty(queue.Rows);

    await queue.ReconcileAsync(id);

    Assert.False(queue.IsCommitted(id));
    Assert.False(queue.NeedsReconciliation(id));
  }

  [Fact]
  public async Task InFlightRefreshPageCannotUndoReviewCompletedWhileItLoaded()
  {
    var reviews = new PenaltyReviewTestService();
    QueueDue(reviews);
    var due = new TaskCompletionSource<bool>();
    var review = new TaskCompletionSource<bool>();
      reviews.ReportDue.Enqueue(async () => { await due.Task; return ReportDue(); });
      reviews.ReportReviews.Enqueue(async () => { await review.Task; return ReportReviewed(); });
    var queue = Make(reviews);
    await queue.LoadAsync(Token);
    var id = queue.Rows[0].Id;
    var confirm = queue.ConfirmAsync(id, Token);
    var refresh = queue.RefreshAsync(Token);

    review.SetResult(true);
    await confirm;
    due.SetResult(true);
    await refresh;

    Assert.NotNull(queue.Rows[0].ReviewedAt);
    Assert.True(queue.IsCommitted(id));
    Assert.False(queue.CanConfirm(id));
  }

  [Fact]
  public async Task ForbiddenReconciliationLosesPermissionButKeepsReconciliationMarker()
  {
    var reviews = new PenaltyReviewTestService();
    QueueDue(reviews);
    QueueReview(reviews, Http(HttpStatusCode.ServiceUnavailable));
    var service = Exact(() => Task.FromException<DateTimeOffset?>(Http(HttpStatusCode.Forbidden)));
    var queue = Make(reviews, service);
    await queue.LoadAsync(Token);
    var id = queue.Rows[0].Id;

    await queue.ConfirmAsync(id, Token);

    Assert.False(queue.IsAuthorized);
    Assert.True(queue.NeedsReconciliation(id));
    Assert.False(queue.CanConfirm(id));
    Assert.Contains("administrators", queue.ActionError(id), StringComparison.Ordinal);
  }

  [Fact]
  public async Task ReportNonAdministratorsNeverFetch()
  {
    var reviews = new PenaltyReviewTestService();
    var reportOnly = new IntegrityCapabilities(true, true, true, true, true, true);
    var service = new ModerationIntegrityTestService();
    var report = new ReportIntegrityPenaltyReviewViewModel(
        service, reviews, Admin, capabilities: reportOnly);
    QueueDue(reviews);

    await report.LoadAsync(Token);

    Assert.True(report.IsAuthorized);
    foreach (var viewer in new NavigationViewer[] { new(false, []), new(true, ["moderator"]) })
    {
      var denied = Make(reviews, service, viewer);
      await denied.LoadAsync(Token);
      await denied.RefreshAsync(Token);
      Assert.False(denied.IsAuthorized);
      Assert.Contains("administrators", denied.ErrorMessage, StringComparison.Ordinal);
    }
    Assert.Single(reviews.DueCursors);
  }

  [Fact]
  public async Task ContinuationFailureKeepsRowsAndLocaleChangeNotifiesWithoutFetching()
  {
    var reviews = new PenaltyReviewTestService();
    QueueDue(reviews, ".page-1");
    reviews.ReportDue.Enqueue(() => Task.FromException<ReportIntegrityPenaltiesResponse>(
        Http(HttpStatusCode.BadGateway)));
    using var viewModel = new ReportIntegrityPenaltyReviewViewModel(
        new ModerationIntegrityTestService(), reviews, Admin);
    var changed = new List<string?>();
    viewModel.PropertyChanged += (_, args) => changed.Add(args.PropertyName);
    await viewModel.LoadAsync(Token);

    await viewModel.LoadMoreAsync(Token);

    Assert.Single(viewModel.Rows);
    Assert.NotNull(viewModel.ErrorMessage);
    Assert.True(viewModel.CanLoadMore);
    changed.Clear();
    viewModel.OnUiLocaleChanged();
    Assert.Contains(nameof(viewModel.ErrorMessage), changed);
  }
}
