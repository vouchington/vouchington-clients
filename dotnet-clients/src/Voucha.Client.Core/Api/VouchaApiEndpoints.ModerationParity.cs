namespace Voucha.Client.Core.Api;

public static partial class VouchaApiEndpoints
{
  public static ApiRequest Dispute(string id, bool primary = false) =>
      Get($"/api/v1/disputes/{Path(id)}", Query(("consistency", primary ? "primary" : null)));

  public static ApiRequest UpdateDispute(
      string id,
      string? publicResponse = null,
      string? internalNotes = null)
  {
    if (publicResponse is null && internalNotes is null)
    {
      throw new ArgumentException(
          "At least one dispute draft field must be provided.",
          nameof(publicResponse));
    }

    return new(HttpMethod.Patch, $"/api/v1/disputes/{Path(id)}")
    {
      Body = new UpdateDisputeBody(publicResponse, internalNotes),
    };
  }

  public static ApiRequest DisputeApproval(string id, string publicResponse) =>
      new(HttpMethod.Post, $"/api/v1/disputes/{Path(id)}/approval")
      {
        Body = new UpdateDisputeBody(publicResponse, null),
      };

  public static ApiRequest DisputeDelivery(string id) =>
      new(HttpMethod.Post, $"/api/v1/disputes/{Path(id)}/delivery");

  public static ApiRequest DisputeResolution(
      string id,
      ModerationDisputeResolutionAction action)
  {
    return new(HttpMethod.Post, $"/api/v1/disputes/{Path(id)}/resolution")
    {
      Body = new ResolveDisputeBody(action),
    };
  }

  public static ApiRequest DisputeResolutionDrafts(string id) =>
      new(HttpMethod.Post, $"/api/v1/disputes/{Path(id)}/resolution-drafts");

  public static ApiRequest ModerationExposure() =>
      Get("/api/v1/moderation/exposure");

  public static ApiRequest RecordModerationReveal(
      string? postId,
      string? reportId,
      ModerationRevealSurface surface) =>
      new(HttpMethod.Post, "/api/v1/moderation/reveals")
      {
        Body = new ModerationRevealBody(postId, reportId, surface),
      };
}
