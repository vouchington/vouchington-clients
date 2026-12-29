namespace Voucha.Client.Core.Api;

public sealed partial class VouchaApiClient
{
  public Task<CommunityInvitePreviewResponse> PreviewCommunityInviteAsync(
      PreviewCommunityInviteRequest request,
      CancellationToken cancellationToken = default) =>
      SendAsync<CommunityInvitePreviewResponse>(
          VouchaApiEndpoints.PreviewCommunityInvite(Require(request)),
          cancellationToken);

  public Task<CommunityInviteDecisionResponse> DecideCommunityInviteAsync(
      DecideCommunityInviteRequest request,
      CancellationToken cancellationToken = default) =>
      SendAsync<CommunityInviteDecisionResponse>(
          VouchaApiEndpoints.DecideCommunityInvite(Require(request)),
          cancellationToken);
}
