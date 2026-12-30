using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.MembershipAdministration;

public sealed class MembershipRefundReview(VouchaApiClient client, ISessionStore session)
{
  private readonly (string? AccountId, long Epoch) owner = session.Current.MemberBinding;
  private readonly HashSet<string> confirmed = new(StringComparer.Ordinal);
  private CancellationTokenSource? active;
  public string? UserId { get; private set; }
  public bool Busy => active is not null;
  public IReadOnlyList<MembershipRefundOperation> Operations { get; private set; } = [];
  public UiMessageKey? Message { get; private set; }
  public bool Authorized => Allows(session.Current);

  public bool Allows(SessionSnapshot snapshot) =>
      snapshot is { IsAuthenticated: true, IsStaffMfaRequired: false } && snapshot.MemberBinding == owner &&
      snapshot.Identity?.Roles?.Contains("administrator", StringComparer.Ordinal) == true;

  public void Clear()
  {
    var previous = active;
    active = null;
    UserId = null;
    confirmed.Clear();
    Operations = [];
    Message = null;
    previous?.Cancel();
  }

  public async Task LoadAsync(string userId)
  {
    if (!Authorized || string.IsNullOrWhiteSpace(userId)) { Clear(); return; }
    if (Busy && UserId == userId) return;
    if (UserId != userId) Clear();
    UserId = userId;
    Message = null;
    using var request = new CancellationTokenSource();
    active = request;
    try { await ReadAsync(userId, request).ConfigureAwait(true); }
    finally { Finish(request); }
  }

  // Keep previously loaded operations for the same member until a new snapshot arrives.
  private async Task ReadAsync(string userId, CancellationTokenSource request)
  {
    try
    {
      var endpoint = VouchaApiEndpoints.MembershipRefundableCharges(userId) with { ExpectedSessionEpoch = owner.Epoch };
      var response = await client.SendAsync<RefundableCharges>(endpoint, request.Token).ConfigureAwait(true);
      if (active != request || !Authorized) return;
      if (response.Operations is null || response.Operations.Any(row => row?.Amount is null || string.IsNullOrWhiteSpace(row.Id)))
      {
        Message = UiMessageKey.ExtractedAdminMembershipRefundPanelChargesUnavailable;
        return;
      }
      Operations = response.Operations.Where(row => !confirmed.Contains(row.Id)).ToArray();
      if (response.ChargesErrorCode is not null)
        Message = UiMessageKey.ExtractedAdminMembershipRefundPanelChargesUnavailable;
    }
    catch (Exception error) when (error is HttpRequestException or IOException or OperationCanceledException or UnauthorizedAccessException)
    {
      if (active != request) return;
      if (LostAccess(error)) Operations = [];
      Message = UiMessageKey.ExtractedAdminMembershipRefundPanelChargesUnavailable;
    }
  }

  private static bool LostAccess(Exception error) => error is UnauthorizedAccessException or
      HttpRequestException { StatusCode: System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden };

  // The caller confirms a particular row instance. Any reload invalidates that confirmation.
  public async Task CloseAsync(MembershipRefundOperation operation, string reason)
  {
    ArgumentNullException.ThrowIfNull(operation);
    if (!Authorized) { Clear(); return; }
    if (Busy || !Operations.Any(row => ReferenceEquals(row, operation)) ||
        reason is not ("refunded_outside_app" or "lost_dispute" or "paid_by_other_means")) return;
    using var request = new CancellationTokenSource();
    active = request;
    Operations = Operations.Where(row => row.Id != operation.Id).ToArray();
    Message = null;
    try
    {
      await client.ResolveMembershipRefundAsync(operation.Id, reason, owner.Epoch, request.Token).ConfigureAwait(true);
      if (active != request || !Authorized || UserId is null) return;
      confirmed.Add(operation.Id);
      Message = UiMessageKey.SharedMembershipRefundClosed;
      await ReadAsync(UserId, request).ConfigureAwait(true);
    }
    catch (Exception error) when (error is HttpRequestException or IOException or OperationCanceledException or UnauthorizedAccessException)
    {
      if (active != request) return;
      if (LostAccess(error)) Operations = [];
      Message = (error as VouchaApiException)?.ErrorCode switch
      {
        "MEMBERSHIP_REFUND_STOPPED" => UiMessageKey.SharedMembershipRefundStopped,
        "MEMBERSHIP_REFUND_BUSY" => UiMessageKey.SharedMembershipRefundBusy,
        "MEMBERSHIP_REFUND_CLOSED" => UiMessageKey.SharedMembershipRefundClosed,
        "MEMBERSHIP_REFUND_COMPLETE" or "MEMBERSHIP_REFUND_NOT_FOUND" => UiMessageKey.SharedMembershipRefundGone,
        _ => UiMessageKey.SharedMembershipRefundCloseFailed,
      };
    }
    finally { Finish(request); }
  }

  private void Finish(CancellationTokenSource request)
  {
    if (active != request) return;
    active = null;
    if (!Authorized) Clear();
  }
}
