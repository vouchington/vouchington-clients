namespace Voucha.Client.Core.Api;

public static partial class VouchaApiEndpoints
{
  public static ApiRequest PreviewCommunityInvite(PreviewCommunityInviteRequest body) =>
      new(HttpMethod.Post, "/api/v1/communities/invite-previews") { Body = body };

  public static ApiRequest DecideCommunityInvite(DecideCommunityInviteRequest body) =>
      new(HttpMethod.Post, "/api/v1/communities/invite-decisions") { Body = body };
}
