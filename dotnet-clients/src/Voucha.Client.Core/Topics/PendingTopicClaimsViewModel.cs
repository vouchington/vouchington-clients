using System.Net;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Pagination;

namespace Voucha.Client.Core.Topics;

public enum TopicClaimDecision { Verify, Reject, Revoke }

public sealed class PendingTopicClaimsViewModel
{
  private readonly CursorPaginationState<TopicClaim, string> pending = new(claim => claim.Id);
  private readonly CursorPaginationState<TopicClaim, string> verified = new(claim => claim.Id);
  private CursorPaginationState<TopicClaim, string> Pages => ShowingVerified ? verified : pending;
  private readonly Dictionary<string, TopicClaimDecision> completed = new(StringComparer.Ordinal);
  private object? saving;
  private readonly VouchaApiClient client;
  private readonly ISessionStore session;
  private readonly (string? AccountId, long Epoch) viewer;

  public PendingTopicClaimsViewModel(VouchaApiClient client, ISessionStore session)
  {
    ArgumentNullException.ThrowIfNull(session);
    this.client = client;
    this.session = session;
    viewer = session.Current.MemberBinding;
  }

  public bool IsAuthorized => Allows(session.Current);
  public bool Allows(SessionSnapshot snapshot) => CanReview(snapshot) && viewer == snapshot.MemberBinding;
  public static bool CanReview(SessionSnapshot snapshot) => snapshot?.IsAuthenticated == true && !snapshot.IsStaffMfaRequired &&
      snapshot.Identity?.Roles?.Any(role => role is "administrator" or "moderator") == true;
  public bool ShowingVerified { get; private set; }
  public bool DecisionFailed { get; private set; }
  public bool IsLoading => Pages.IsLoading || saving is not null;
  public bool HasMore => Pages.HasMore;
  private UiMessageKey? accessError;
  public UiMessageKey? LoadError => accessError ?? (Pages.LastError is null
      ? null : UiMessageKey.NativeSwiftModerationReportsReviewQueueLoadFailed);
  public bool HasError => LoadError is not null;
  public IReadOnlyList<TopicClaim> Claims => Pages.Items;

  public void Clear()
  {
    accessError = null;
    pending.Reset();
    verified.Reset();
    completed.Clear();
    saving = null;
    DecisionFailed = false;
    ShowingVerified = false;
  }

  public Task SwitchQueueAsync(CancellationToken cancellationToken)
  {
    if (!IsAuthorized)
    {
      Clear();
      return Task.CompletedTask;
    }
    if (IsLoading || cancellationToken.IsCancellationRequested) return Task.CompletedTask;
    accessError = null;
    ShowingVerified = !ShowingVerified;
    DecisionFailed = false;
    return Pages.HasLoadedPage || HasError ? Task.CompletedTask : LoadMoreAsync(cancellationToken);
  }

  private bool InQueue(TopicClaim claim) =>
      claim.RejectedAt is null && claim.RevokedAt is null && (claim.VerifiedAt is not null) == ShowingVerified &&
      (!completed.TryGetValue(claim.Id, out var decision) || (ShowingVerified && decision == TopicClaimDecision.Verify));

  public async Task DecideAsync(TopicClaim claim, TopicClaimDecision decision, string? reason, CancellationToken token)
  {
    ArgumentNullException.ThrowIfNull(claim);
    if (!IsAuthorized)
    {
      Clear();
      return;
    }
    var note = reason?.Trim() ?? string.Empty;
    if (IsLoading || token.IsCancellationRequested || !Claims.Any(item => ReferenceEquals(item, claim)) ||
        !InQueue(claim) || (decision == TopicClaimDecision.Revoke) != ShowingVerified ||
        (decision != TopicClaimDecision.Verify && note.Length == 0)) return;

    var request = new object();
    saving = request;
    DecisionFailed = false;
    try
    {
      var response = await (decision switch
      {
        TopicClaimDecision.Verify => client.VerifyTopicClaimAsync(claim.Id, viewer.Epoch, token),
        TopicClaimDecision.Reject => client.RejectTopicClaimAsync(claim.Id, note, viewer.Epoch, token),
        TopicClaimDecision.Revoke => client.RevokeTopicClaimAsync(claim.Id, note, viewer.Epoch, token),
        _ => throw new ArgumentOutOfRangeException(nameof(decision)),
      }).ConfigureAwait(true);
      if (saving != request || token.IsCancellationRequested || !IsAuthorized) return;
      if (response.Claim is not { } updated || updated.Id != claim.Id ||
          updated.TopicId != claim.TopicId || updated.ClaimantUserId != claim.ClaimantUserId ||
          !Matches(updated, decision))
      {
        DecisionFailed = true;
        return;
      }
      completed[claim.Id] = decision;
      Pages.Remove(item => item.Id == claim.Id);
      if (decision == TopicClaimDecision.Verify && verified.HasLoadedPage)
        verified.ReplaceItems([updated, .. verified.Items]);
    }
    catch (Exception error) when (error is HttpRequestException or IOException or OperationCanceledException)
    {
      if (saving != request || token.IsCancellationRequested) return;
      if (AccessError(error) is { } key) ClearForAccessError(key);
      else DecisionFailed = true;
    }
    finally
    {
      if (saving == request) saving = null;
      if (!IsAuthorized) Clear();
    }
  }

  private static bool Matches(TopicClaim updated, TopicClaimDecision decision) => decision switch
  {
    TopicClaimDecision.Verify => updated is { VerifiedAt: not null, RejectedAt: null, RevokedAt: null },
    TopicClaimDecision.Reject => updated is { RejectedAt: not null, VerifiedAt: null, RevokedAt: null },
    TopicClaimDecision.Revoke => updated.RevokedAt is not null,
    _ => false,
  };

  public async Task LoadMoreAsync(CancellationToken cancellationToken = default)
  {
    if (!IsAuthorized)
    {
      Clear();
      return;
    }
    if (IsLoading || cancellationToken.IsCancellationRequested) return;
    accessError = null;
    var pages = Pages;
    var request = pages.BeginNextPage();
    while (request is not null)
    {
      try
      {
        var page = await (ShowingVerified
            ? client.FetchVerifiedTopicClaimsAsync(request.Cursor, viewer.Epoch, cancellationToken)
            : client.FetchPendingTopicClaimsAsync(request.Cursor, expectedSessionEpoch: viewer.Epoch, cancellationToken: cancellationToken))
            .ConfigureAwait(true);
        if (!pages.IsCurrent(request)) return;
        cancellationToken.ThrowIfCancellationRequested();
        if (!IsAuthorized)
        {
          Clear();
          return;
        }
        var cursor = page.PageInfo?.EndCursor;
        var more = page.PageInfo?.HasNextPage == true && !string.IsNullOrEmpty(cursor) && cursor != request.Cursor;
        pages.Complete(request, page.Claims.Where(InQueue), cursor, more);
      }
      catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
      {
        pages.Cancel(request);
        return;
      }
      catch (Exception error) when (error is HttpRequestException or IOException or OperationCanceledException)
      {
        if (!pages.IsCurrent(request)) return;
        if (!IsAuthorized) Clear();
        else if (cancellationToken.IsCancellationRequested) pages.Cancel(request);
        else if (AccessError(error) is { } key) ClearForAccessError(key);
        else pages.Fail(request, nameof(LoadMoreAsync));
        return;
      }
      request = pages.ContinueThroughEmptyPage();
    }
  }

  private void ClearForAccessError(UiMessageKey key)
  {
    // Drop both queues' evidence and cursors, keeping only the selected queue for a fresh read.
    var wasVerified = ShowingVerified;
    Clear();
    ShowingVerified = wasVerified;
    accessError = key;
  }

  private static UiMessageKey? AccessError(Exception error) => error switch
  {
    VouchaApiException { IsStaffMfaRequired: true } => UiMessageKey.SharedStaffMfaBannerTitle,
    HttpRequestException { StatusCode: HttpStatusCode.Unauthorized } => UiMessageKey.NativeDotnetCsharpSignedOut,
    HttpRequestException { StatusCode: HttpStatusCode.Forbidden } => UiMessageKey.NativeDotnetModerationRebasedRestrictedTarget,
    _ => null,
  };
}
