using System.Net;
using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Support;

namespace Voucha.Client.Core.Communities;

public sealed partial class CommunityActionViewModel
{
  private string? invitationName;
  private bool unavailable;
  private UiMessageKey? decision;

  public bool InvitationById => Code?.StartsWith("id-", StringComparison.Ordinal) == true;
  public bool CanDecideInvitation => kind == CommunityActionKind.RedeemInvite &&
      !string.IsNullOrWhiteSpace(Code) && State != LoadState.Loading && decision is null && !unavailable &&
      (!InvitationById || invitationName is not null);
  public bool CanReloadInvitation => InvitationById && !unavailable && invitationName is null && State == LoadState.Error;
  public UiText? InvitationMessage => decision is { } key
      ? UiText.Localized(key)
      : invitationName is { } name
          ? UiText.Localized(UiMessageKey.ExtractedCommunitiesInvitationJoin, ("community", UiText.UserContent(name)))
          : null;

  public void ResetInvitation(bool keepCompletedDecision = false)
  {
    if (kind != CommunityActionKind.RedeemInvite) return;
    ++submissionRevision;
    invitationName = null;
    if (!keepCompletedDecision) decision = null;
    unavailable = false;
    ErrorMessage = null;
    State = decision is null ? LoadState.Idle : LoadState.Loaded;
    OnPropertyChanged(nameof(InvitationMessage));
  }

  public async Task PreviewInvitationAsync(CancellationToken cancellationToken = default)
  {
    if (kind != CommunityActionKind.RedeemInvite || string.IsNullOrWhiteSpace(Code) ||
        State == LoadState.Loading || decision is not null || unavailable) return;
    var revision = ++submissionRevision;
    ErrorMessage = null;
    State = LoadState.Loading;
    if (InvitationById && !Guid.TryParseExact(Code[3..], "D", out _))
    {
      InvitationUnavailable();
      return;
    }
    try
    {
      var preview = await service.PreviewCommunityInviteAsync(new(Code), cancellationToken).ConfigureAwait(true);
      if (revision != submissionRevision) return;
      invitationName = string.IsNullOrEmpty(preview.Name) ? null : preview.Name;
      if (InvitationById && invitationName is null)
      {
        InvitationUnavailable();
        return;
      }
      State = LoadState.Idle;
    }
    catch (Exception ex) when (ex is VouchaApiException or HttpRequestException or InvalidOperationException or JsonException or OperationCanceledException)
    {
      if (revision != submissionRevision) return;
      if (InvitationById)
      {
        capErrorKey = UiMessageKey.NativeDotnetCsharpActionFailed;
        State = LoadState.Error;
      }
      else
      {
        State = LoadState.Idle;
      }
    }
  }

  public async Task<bool> DecideInvitationAsync(bool accept, CancellationToken cancellationToken = default)
  {
    if (!CanDecideInvitation || (!InvitationById && !accept)) return false;
    var revision = ++submissionRevision;
    State = LoadState.Loading;
    ErrorMessage = null;
    try
    {
      if (InvitationById)
      {
        await service.DecideCommunityInviteAsync(new(Code![3..], accept ? "accept" : "decline"), cancellationToken).ConfigureAwait(true);
      }
      else
      {
        await service.RedeemInviteAsync(new(Code!), cancellationToken).ConfigureAwait(true);
      }
      if (revision != submissionRevision) return false;
      decision = accept ? UiMessageKey.ExtractedCommunitiesInviteItemAcceptedA00fb0c5 :
          UiMessageKey.ExtractedCommunitiesInviteItemDeclinedDce083a2;
      State = LoadState.Loaded;
      return true;
    }
    catch (Exception ex) when (ex is VouchaApiException or HttpRequestException or InvalidOperationException or JsonException or OperationCanceledException)
    {
      if (revision != submissionRevision) return false;
      if (InvitationById && ex is VouchaApiException { StatusCode: HttpStatusCode.NotFound })
      {
        InvitationUnavailable();
      }
      else if (!HandleLoadException(ex))
      {
        capErrorKey = UiMessageKey.NativeDotnetCsharpActionFailed;
        State = LoadState.Error;
      }
      return false;
    }
  }

  private void InvitationUnavailable()
  {
    unavailable = true;
    invitationName = null;
    capErrorKey = UiMessageKey.NativeDotnetCsharpActionFailed;
    State = LoadState.Error;
  }
}
