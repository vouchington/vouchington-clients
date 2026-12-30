using Voucha.Client.Core.Api;

namespace Voucha.Client.Core.Communities;

public partial interface ICommunitiesService
{
  Task<CommunityClassifierSlotResponse> FetchClassifierSlotAsync(string community, CancellationToken token);
  Task<CommunityClassifierSlotResponse> ClaimClassifierSlotAsync(string community, string? from, CancellationToken token);
  Task<CommunityClassifierSlotResponse> ReleaseClassifierSlotAsync(string community, CancellationToken token);
}

public sealed partial class ApiCommunitiesService
{
  public Task<CommunityClassifierSlotResponse> FetchClassifierSlotAsync(string community, CancellationToken token) =>
      client.FetchCommunityClassifierSlotAsync(community, token);

  public Task<CommunityClassifierSlotResponse> ClaimClassifierSlotAsync(string community, string? from, CancellationToken token) =>
      client.ClaimCommunityClassifierSlotAsync(community, from, token);

  public Task<CommunityClassifierSlotResponse> ReleaseClassifierSlotAsync(string community, CancellationToken token) =>
      client.ReleaseCommunityClassifierSlotAsync(community, token);
}
