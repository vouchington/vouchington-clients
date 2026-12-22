using System.Net;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Moderation;
using Voucha.Client.Core.Navigation;
using Xunit;

namespace Voucha.Client.Core.Tests.Moderation;

public sealed class ModerationDisputesPendingRerunTests
{
  private const string QueuedRun = "dispute-rerun-job-1";
  private readonly ReportJudgementAdmissionStore store = new();
  private readonly ModerationDisputesTestService service = new();

  [Fact]
  public async Task AFailedFirstReadKeepsPendingAcrossReopenUntilTheExactRunIsRead()
  {
    var first = await LoadedAsync();
    var dispute = first.Disputes.Single();
    service.NextFetchError = ModerationDisputesTestService.AmbiguousFailure();
    await first.RerunAsync(dispute, TestContext.Current.CancellationToken);
    Assert.True(first.IsMutationAmbiguous(dispute));

    var reopened = Create();
    await reopened.LoadAsync(TestContext.Current.CancellationToken);
    service.NextFetchError = ModerationDisputesTestService.AmbiguousFailure();
    await Assert.ThrowsAsync<HttpRequestException>(() =>
        reopened.FetchDetailAsync(dispute.Id, TestContext.Current.CancellationToken));
    service.Refreshes.Enqueue(dispute with { AiDraftedAt = Later, AiDraftRunId = "older-run" });
    var stale = await reopened.FetchDetailAsync(dispute.Id, TestContext.Current.CancellationToken);
    Assert.False(reopened.CanRerun(stale));
    Assert.Equal("native.swift.reviewDisputes.rerunStillProcessing", reopened.AIDraftStatusKey(stale)?.Value);

    service.Refreshes.Enqueue(dispute with { AiDraftedAt = Later, AiDraftRunId = QueuedRun });
    await reopened.RefreshAmbiguousAsync(dispute.Id, TestContext.Current.CancellationToken);

    Assert.True(reopened.CanRerun(reopened.Disputes.Single()));
    Assert.False(reopened.IsMutationAmbiguous(reopened.Disputes.Single()));
    Assert.Single(service.Calls, call => call == $"rerun:{dispute.Id}");
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task ALostEnqueueResponseLocksOnlyRerunUntilATerminalChange(bool undecodable)
  {
    var viewModel = await LoadedAsync();
    var dispute = viewModel.Disputes.Single();
    service.FailNext(undecodable
        ? new VouchaApiDecodeException("unreadable")
        : ModerationDisputesTestService.AmbiguousFailure());

    await viewModel.RerunAsync(dispute, TestContext.Current.CancellationToken);
    await viewModel.RerunAsync(dispute, TestContext.Current.CancellationToken);

    Assert.True(viewModel.IsMutationAmbiguous(dispute));
    Assert.False(viewModel.CanRerun(dispute));
    viewModel.SetPublicResponseDraft(dispute, "Ready");
    Assert.True(viewModel.CanApprove(dispute));
    service.Refreshes.Enqueue(dispute with
    {
      AiDraftedAt = Later,
      AiDraftRunId = "unknown-run",
      LatestLifecycleChangeId = "unknown-change",
    });
    await viewModel.RefreshAmbiguousAsync(dispute.Id, TestContext.Current.CancellationToken);
    Assert.True(viewModel.IsMutationAmbiguous(dispute));

    await viewModel.ApproveAsync(dispute, TestContext.Current.CancellationToken);

    Assert.False(viewModel.IsMutationAmbiguous(viewModel.Disputes.Single()));
    Assert.Single(service.Calls, call => call == $"rerun:{dispute.Id}");
  }

  [Fact]
  public async Task ARejectedEnqueueLeavesRerunAvailable()
  {
    var viewModel = await LoadedAsync();
    var dispute = viewModel.Disputes.Single();
    service.FailNext(new HttpRequestException("invalid", null, HttpStatusCode.UnprocessableEntity));

    await viewModel.RerunAsync(dispute, TestContext.Current.CancellationToken);

    Assert.False(viewModel.IsMutationAmbiguous(dispute));
    Assert.True(viewModel.CanRerun(dispute));
  }

  [Fact]
  public async Task CancellationDuringTheEnqueueStillRecordsTheAdmittedRun()
  {
    var viewModel = await LoadedAsync();
    var dispute = viewModel.Disputes.Single();
    var queued = new TaskCompletionSource<ModerationDisputeQueueResponse>();
    service.PendingRerun = queued;
    using var cancellation = new CancellationTokenSource();

    var rerun = viewModel.RerunAsync(dispute, cancellation.Token);
    await cancellation.CancelAsync();
    queued.SetResult(new(true, "staff-1", QueuedRun));
    await Assert.ThrowsAnyAsync<OperationCanceledException>(() => rerun);

    Assert.False(service.RerunToken!.Value.CanBeCanceled);
    var reopened = Create();
    await reopened.LoadWithDetailAsync(TestContext.Current.CancellationToken);
    var row = reopened.Disputes.Single() with
    {
      AiDraftRequestedRunId = QueuedRun,
      AiDraftRequestedRunStatus = ModerationRunStatus.Failed,
    };
    Assert.Equal("native.swift.reviewDisputes.rerunFailed", reopened.AIDraftStatusKey(row)?.Value);
  }

  [Theory]
  [InlineData("staff-2", "https://api.example")]
  [InlineData("staff-1", "https://other.example")]
  public async Task AnotherAccountCannotSeeOrSettleThePendingRerun(string identity, string apiBaseUrl)
  {
    var owner = await LoadedAsync();
    var dispute = owner.Disputes.Single();
    service.FailNext(ModerationDisputesTestService.AmbiguousFailure());
    await owner.RerunAsync(dispute, TestContext.Current.CancellationToken);

    var other = Create(identity, apiBaseUrl);
    service.Current = dispute with { Status = ModerationDisputeStatus.Resolved };
    await other.LoadWithDetailAsync(TestContext.Current.CancellationToken);

    Assert.False(other.IsMutationAmbiguous(dispute));
    Assert.True(owner.IsMutationAmbiguous(dispute));
  }

  [Fact]
  public async Task SigningOutHidesPendingAndIgnoresTheLateRead()
  {
    var provider = new MutableNavigationViewerProvider();
    provider.SetViewer(Staff("staff-1"));
    var viewModel = Create(provider: provider);
    await viewModel.LoadWithDetailAsync(TestContext.Current.CancellationToken);
    var dispute = viewModel.Disputes.Single();
    var read = new TaskCompletionSource<ModerationDisputeResponse>();
    service.PendingDetail = read;
    var rerun = viewModel.RerunAsync(dispute, TestContext.Current.CancellationToken);

    provider.SetViewer(NavigationViewer.Anonymous);
    read.SetResult(new(dispute with { AiDraftRunId = QueuedRun }));
    await rerun;

    Assert.False(viewModel.CanAccess);
    Assert.False(viewModel.IsMutationAmbiguous(dispute));
    Assert.Null(viewModel.AIDraftStatusKey(dispute));
    var returned = Create();
    await returned.LoadWithDetailAsync(TestContext.Current.CancellationToken);
    Assert.True(returned.IsMutationAmbiguous(dispute));
  }

  private static DateTimeOffset Later { get; } = DateTimeOffset.UtcNow.AddDays(1);

  private static NavigationViewer Staff(string identity) => new(true, ["moderator"], IdentityId: identity);

  private ModerationDisputesViewModel Create(
      string identity = "staff-1",
      string apiBaseUrl = "https://api.example",
      INavigationViewerProvider? provider = null) =>
      new(service, Staff(identity), 1, _ => Task.CompletedTask,
          viewerProvider: provider, admissionStore: store, apiBaseUrl: new Uri(apiBaseUrl));

  private async Task<ModerationDisputesViewModel> LoadedAsync()
  {
    var viewModel = Create();
    await viewModel.LoadWithDetailAsync(TestContext.Current.CancellationToken);
    return viewModel;
  }
}
