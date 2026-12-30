using System.Text.Json.Serialization;

namespace Voucha.Client.Core.Api;

public sealed record CommunityClassifierSource(string Slug, string Name);

public sealed record CommunityClassifierSlot(
    bool Active, bool Owned, int Limit, int Used,
    [property: JsonPropertyName("can_claim")] bool CanClaim,
    [property: JsonPropertyName("can_release")] bool CanRelease,
    [property: JsonPropertyName("can_move")] bool CanMove,
    [property: JsonPropertyName("blocked_reason"), JsonIgnore(Condition = JsonIgnoreCondition.Never)] string? BlockedReason,
    [property: JsonPropertyName("move_sources")] IReadOnlyList<CommunityClassifierSource> MoveSources);

public sealed record CommunityClassifierSlotResponse(
    [property: JsonPropertyName("classifier_slot"), JsonRequired, JsonIgnore(Condition = JsonIgnoreCondition.Never)] CommunityClassifierSlot? ClassifierSlot,
    [property: JsonPropertyName("personal_evals_enabled")] bool? PersonalEvalsEnabled = null);

public static partial class VouchaApiEndpoints
{
  private static string SlotPath(string community) => $"/api/v1/communities/{Path(community)}/classifier-slot";

  public static ApiRequest CommunityClassifierSlot(string community) => Get(SlotPath(community));

  public static ApiRequest ClaimCommunityClassifierSlot(string community, string? from = null) =>
      new(HttpMethod.Put, SlotPath(community)) { Body = from is null ? new { } : new { from_community_slug = from } };

  public static ApiRequest ReleaseCommunityClassifierSlot(string community) => new(HttpMethod.Delete, SlotPath(community));
}

public sealed partial class VouchaApiClient
{
  public Task<CommunityClassifierSlotResponse> FetchCommunityClassifierSlotAsync(string community, CancellationToken token) =>
      SendAsync<CommunityClassifierSlotResponse>(VouchaApiEndpoints.CommunityClassifierSlot(community), token);

  public Task<CommunityClassifierSlotResponse> ClaimCommunityClassifierSlotAsync(string community, string? from, CancellationToken token) =>
      SendAsync<CommunityClassifierSlotResponse>(VouchaApiEndpoints.ClaimCommunityClassifierSlot(community, from), token);

  public Task<CommunityClassifierSlotResponse> ReleaseCommunityClassifierSlotAsync(string community, CancellationToken token) =>
      SendAsync<CommunityClassifierSlotResponse>(VouchaApiEndpoints.ReleaseCommunityClassifierSlot(community), token);
}
