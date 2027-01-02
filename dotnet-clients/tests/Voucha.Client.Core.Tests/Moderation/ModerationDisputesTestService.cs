using System.Net;
using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Moderation;
using Voucha.Client.Core.Tests.Api;

namespace Voucha.Client.Core.Tests.Moderation;

internal sealed class ModerationDisputesTestService : IModerationDisputesService
{
  public Queue<StaffModerationDisputeListResponse> SummaryPages { get; } = new();
  public Queue<StaffModerationDisputeListResponse> Pages { get; } = new();
  public List<string> Calls { get; } = [];
  public ModerationDispute Current { get; set; } = Fixture();
  public string? ReviewedResponse { get; private set; }
  public Exception? ApprovalFailure { get; set; }
  public Exception? NextError { get; set; }
  public Exception? NextResolveResponseError { get; set; }
  public bool QueueAccepted { get; set; } = true;
  public Exception? NextFetchError { get; set; }
  public TaskCompletionSource<ModerationDisputeQueueResponse>? PendingRerun { get; set; }
  public CancellationToken? RerunToken { get; private set; }
  public Queue<ModerationDispute> Refreshes { get; } = new();
  public TaskCompletionSource<StaffModerationDisputeListResponse>? PendingFetch { get; set; }
  public TaskCompletionSource<ModerationDisputeResponse>? PendingDetail { get; set; }
  public TaskCompletionSource<ModerationDisputeResponse>? PendingResolve { get; set; }
  public TaskCompletionSource PendingFetchStarted { get; } =
      new(TaskCreationOptions.RunContinuationsAsynchronously);
  public TaskCompletionSource ResolveStarted { get; } =
      new(TaskCreationOptions.RunContinuationsAsynchronously);

  public async Task<StaffModerationDisputeListResponse> FetchDisputesAsync(
      ModerationDisputeStatus status, string? after = null, int limit = 25,
      CancellationToken cancellationToken = default)
  {
    if (SummaryPages.TryDequeue(out var summaryPage)) return summaryPage;
    return await FetchPageAsync(status, after, limit, cancellationToken).ConfigureAwait(false);
  }

  private Task<StaffModerationDisputeListResponse> FetchPageAsync(
      ModerationDisputeStatus status,
      string? after = null,
      int limit = 25,
      CancellationToken cancellationToken = default)
  {
    Calls.Add($"list:{status}:{after ?? "-"}");
    ThrowNext();
    if (PendingFetch is { } pending)
    {
      PendingFetch = null;
      PendingFetchStarted.TrySetResult();
      return pending.Task;
    }
    return Task.FromResult(Pages.TryDequeue(out var page)
        ? page
        : new([Summary(Current with { Status = status })], new PageInfo(null, false, null)));
  }

  public static ModerationDisputeSummary Summary(ModerationDispute dispute) =>
      JsonSerializer.Deserialize<ModerationDisputeSummary>(
          JsonSerializer.Serialize(dispute, VouchaApiJson.Options), VouchaApiJson.Options)!;

  public Task<ModerationDisputeResponse> FetchDisputeAsync(
      string id,
      bool primary = false,
      CancellationToken cancellationToken = default)
  {
    Calls.Add(primary ? $"primary:{id}" : $"fetch:{id}");
    ThrowNext();
    if (NextFetchError is { } fetchError) { NextFetchError = null; throw fetchError; }
    if (PendingDetail is { } pending) { PendingDetail = null; return pending.Task; }
    if (Refreshes.TryDequeue(out var refreshed)) Current = refreshed;
    return Task.FromResult(new ModerationDisputeResponse(Current));
  }

  public Task<ModerationDisputeResponse> UpdatePublicResponseAsync(
      string id,
      string publicResponse,
      CancellationToken cancellationToken = default)
  {
    Calls.Add($"update:{id}:{publicResponse}");
    ThrowNext();
    Current = Current with { PublicResponse = publicResponse, UpdatedAt = DateTimeOffset.UtcNow };
    return Task.FromResult(new ModerationDisputeResponse(Current));
  }

  public Task<ModerationDisputeResponse> ApproveAsync(
      string id,
      string publicResponse,
      CancellationToken cancellationToken = default)
  {
    Calls.Add($"approve:{id}");
    ReviewedResponse = publicResponse;
    if (ApprovalFailure is { } failure) throw failure;
    ThrowNext();
    Current = Current with { ApprovedAt = DateTimeOffset.UtcNow };
    return Task.FromResult(new ModerationDisputeResponse(Current));
  }

  public Task<ModerationDisputeResponse> DeliverAsync(
      string id,
      CancellationToken cancellationToken = default)
  {
    Calls.Add($"deliver:{id}");
    ThrowNext();
    Current = Current with { SentAt = DateTimeOffset.UtcNow };
    return Task.FromResult(new ModerationDisputeResponse(Current));
  }

  public Task<ModerationDisputeResponse> ResolveAsync(
      string id,
      ModerationDisputeResolutionAction action,
      CancellationToken cancellationToken = default)
  {
    Calls.Add($"resolve:{id}:{action}");
    ThrowNext();
    Current = Current with
    {
      Status = action == ModerationDisputeResolutionAction.Dismiss
          ? ModerationDisputeStatus.Dismissed
          : ModerationDisputeStatus.Resolved,
      ResolutionAction = action.ToString().ToLowerInvariant(),
      ResolvedAt = DateTimeOffset.UtcNow,
    };
    if (PendingResolve is { } pending)
    {
      PendingResolve = null;
      ResolveStarted.TrySetResult();
      return pending.Task;
    }
    if (NextResolveResponseError is { } responseError)
    {
      NextResolveResponseError = null;
      throw responseError;
    }
    return Task.FromResult(new ModerationDisputeResponse(Current));
  }

  public Task<ModerationDisputeQueueResponse> RerunResolutionDraftAsync(
      string id,
      CancellationToken cancellationToken = default)
  {
    Calls.Add($"rerun:{id}");
    RerunToken = cancellationToken;
    ThrowNext();
    if (PendingRerun is { } pending) { PendingRerun = null; return pending.Task; }
    return Task.FromResult(new ModerationDisputeQueueResponse(QueueAccepted, "staff-1", "dispute-rerun-job-1"));
  }

  public void FailNext(Exception exception) => NextError = exception;

  private void ThrowNext()
  {
    if (NextError is not { } error) return;
    NextError = null;
    throw error;
  }

  internal static ModerationDispute Fixture()
  {
    var json = ApiFixtureLoader.LoadResponse("native.moderation.disputes.detail.default");
    return JsonSerializer.Deserialize<ModerationDisputeResponse>(json, VouchaApiJson.Options)!.Dispute;
  }

  internal static HttpRequestException AmbiguousFailure() =>
      new("gateway failure", null, HttpStatusCode.BadGateway);
}
