using System.Net;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Notifications;

public sealed class ClaimDecisionViewModel
{
  private readonly VouchaApiClient client;
  private readonly TimeProvider clock;
  private readonly ISessionStore session;
  private readonly string? viewer;
  private readonly string topicId;
  private readonly string claimId;
  private string? after;
  private CancellationTokenSource? active;

  public ClaimDecisionViewModel(VouchaApiClient client, ISessionStore session, string topicId, string claimId, TimeProvider? clock = null)
  {
    ArgumentNullException.ThrowIfNull(session);
    this.client = client;
    this.clock = clock ?? TimeProvider.System;
    this.session = session;
    viewer = session.Current.Identity?.Id;
    this.topicId = topicId;
    this.claimId = claimId;
  }

  public bool IsCurrentViewer => viewer is not null && viewer == session.Current.Identity?.Id;
  public bool IsLoading => active is not null;
  public bool CanLoadMore { get; private set; }
  public DateTimeOffset? RetryAt { get; private set; }
  public string? FormatRetryTime(IUiLocalization localization)
  {
    ArgumentNullException.ThrowIfNull(localization);
    return RetryAt?.ToLocalTime().ToString("G", localization.Culture);
  }

  public UiMessageKey? Error { get; private set; }
  public UiMessageKey? DecisionTitleKey => Claim?.State switch
  {
    "verified" => UiMessageKey.NotificationsKindTopicClaimVerifiedTitle,
    "rejected" => UiMessageKey.NotificationsKindTopicClaimRejectedTitle,
    "revoked" => UiMessageKey.NotificationsKindTopicClaimRevokedTitle,
    "pending" => UiMessageKey.NativeTaxonomyModerationPending,
    _ => null,
  };
  public TopicClaim? Claim { get; private set; }

  public void Clear()
  {
    var previous = active;
    active = null;
    after = null;
    Claim = null;
    CanLoadMore = false;
    Error = null;
    RetryAt = null;
    previous?.Cancel();
  }

  public async Task LoadAsync(CancellationToken cancellationToken = default)
  {
    if (!IsCurrentViewer)
    {
      Clear();
      return;
    }
    if (IsLoading) return;
    using var request = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
    active = request;
    Claim = null;
    CanLoadMore = false;
    Error = null;
    RetryAt = null;
    try
    {
      var page = await client.FetchTopicClaimsAsync(topicId, mineOnly: true, after: after,
          cancellationToken: request.Token).ConfigureAwait(true);
      if (active != request || !IsCurrentViewer || request.IsCancellationRequested) return;
      // The scoped endpoint follows topic merges. The notification keeps the original topic ID.
      Claim = page.Results.FirstOrDefault(item => item.Id == claimId);
      if (Claim is null && page.PageInfo.HasNextPage && page.PageInfo.EndCursor is { Length: > 0 } cursor && cursor != after)
      {
        after = cursor;
        CanLoadMore = true;
      }
    }
    catch (Exception error) when (error is HttpRequestException or OperationCanceledException)
    {
      if (active != request || !IsCurrentViewer || request.IsCancellationRequested) return;
      if (error is VouchaApiException { StatusCode: HttpStatusCode.TooManyRequests, RetryAfter: { } delay } && delay > TimeSpan.Zero)
        RetryAt = clock.GetUtcNow() + delay;
      Error = error switch
      {
        VouchaApiException { IsStaffMfaRequired: true } => UiMessageKey.SharedStaffMfaBannerTitle,
        HttpRequestException { StatusCode: HttpStatusCode.Unauthorized } => UiMessageKey.NativeDotnetCsharpSignedOut,
        HttpRequestException { StatusCode: HttpStatusCode.Forbidden } => UiMessageKey.NativeDotnetModerationRebasedRestrictedTarget,
        HttpRequestException { StatusCode: HttpStatusCode.TooManyRequests } => UiMessageKey.SharedRateLimitRetryLater,
        _ => UiMessageKey.NativeAuthoredPostUnavailable,
      };
    }
    finally
    {
      if (active == request) active = null;
    }
  }
}
