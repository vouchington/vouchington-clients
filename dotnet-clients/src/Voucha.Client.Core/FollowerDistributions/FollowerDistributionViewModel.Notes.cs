using System.Text;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Settings;

namespace Voucha.Client.Core.FollowerDistributions;

public sealed partial class FollowerDistributionViewModel
{
  private readonly ISessionStore sessionStore;
  private readonly SessionSnapshot actor;
  private bool disposed;
  private bool accepted;
  private Guid? distributionId;

  public string? Note { get; set; }
  public int? NoteLimit { get; private set; }
  public bool IsCurrent => !disposed && actor.Identity is { Id.Length: > 0 } identity &&
      actor.MemberBinding == sessionStore.Current.MemberBinding &&
      (currentUserId.Length == 0 || currentUserId == identity.Id);
  public UiMessageKey? ProfileAudience => SettingsOptionSets.AudienceOptions
      .FirstOrDefault(option => option.Value == actor.Identity?.SharesVisibility).LabelText.Key;
  private string? NormalizedNote => string.IsNullOrWhiteSpace(Note) ? null : Note.Trim();
  public bool NoteFits => NormalizedNote is not { } note ||
      (NoteLimit is { } max && note.EnumerateRunes().Count() <= max);
  private bool CanWrite => IsCurrent && !IsSending && !IsSharing && !accepted && NoteFits;
  public bool CanShare => CanWrite && ProfileAudience is not null &&
      actor.Identity?.SharesVisibility == sessionStore.Current.Identity?.SharesVisibility;
  public bool CanWithdraw => IsCurrent && !IsSharing && distributionId.HasValue;

  public Task<bool> SubmitAsync(CancellationToken cancellationToken = default) =>
      CanSubmit ? DistributeAsync(false, cancellationToken) : Task.FromResult(false);

  public Task<bool> ShareAsync(CancellationToken cancellationToken = default) =>
      CanShare ? DistributeAsync(true, cancellationToken) : Task.FromResult(false);

  private ApiRequest DistributionRequest(bool share)
  {
    if (share)
      return targetKind == FollowerDistributionTargetKind.Post
          ? VouchaApiEndpoints.SharePostWithFollowers(targetId, NormalizedNote)
          : VouchaApiEndpoints.ShareRssFeedItemWithFollowers(targetId, NormalizedNote);

    var audience = IsSelectedAudience ? FollowerDistributionBody.Selected(selectedIds.ToArray()) : FollowerDistributionBody.AllFollowers();
    var body = audience with { Note = NormalizedNote };
    return targetKind == FollowerDistributionTargetKind.Post
        ? VouchaApiEndpoints.SendPostToFollowers(targetId, body)
        : VouchaApiEndpoints.SendRssFeedItemToFollowers(targetId, body);
  }

  private async Task<bool> DistributeAsync(bool share, CancellationToken token)
  {
    var generation = recipientLimitGeneration;
    var request = DistributionRequest(share) with { ExpectedSessionEpoch = actor.NativeSessionEpoch };
    IsSharing = share;
    IsSending = !share;
    Error = null;
    try
    {
      var receipt = await client.SendAsync<FollowerDistributionAcceptedResponse>(request, token).ConfigureAwait(true);
      if (!IsCurrent || generation != recipientLimitGeneration) return false;
      if (receipt.Status != "accepted" || !Guid.TryParseExact(receipt.DistributionId, "D", out var id) || id == Guid.Empty)
        throw new InvalidDataException();
      accepted = true;
      Note = null;
      if (share) distributionId = id;
      return true;
    }
    catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or UnauthorizedAccessException or InvalidDataException)
    {
      if (IsCurrent && generation == recipientLimitGeneration) Error = ex;
      return false;
    }
    finally { IsSharing = IsSending = false; }
  }

  public async Task<bool> WithdrawAsync(CancellationToken cancellationToken = default)
  {
    if (!CanWithdraw || distributionId is not { } id) return false;
    var generation = recipientLimitGeneration;
    IsSharing = true;
    Error = null;
    try
    {
      var request = VouchaApiEndpoints.DeleteShare(id) with { ExpectedSessionEpoch = actor.NativeSessionEpoch };
      await client.SendAsync(request, cancellationToken).ConfigureAwait(true);
      if (!IsCurrent || generation != recipientLimitGeneration) return false;
      distributionId = null;
      return true;
    }
    catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or UnauthorizedAccessException)
    {
      if (IsCurrent && generation == recipientLimitGeneration) Error = ex;
      return false;
    }
    finally { IsSharing = false; }
  }

  private void ResetDistribution()
  {
    Note = null;
    NoteLimit = null;
    NoteLimitUnavailable = false;
    distributionId = null;
    accepted = false;
  }
}
