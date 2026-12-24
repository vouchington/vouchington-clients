namespace Voucha.Client.Core.Api;

public static partial class VouchaApiEndpoints
{
  public static ApiRequest TopicExperienceSummary(string topicIdOrSlug) =>
      Get($"/api/v1/topics/{Path(topicIdOrSlug)}/experience-summary");
}

public sealed partial class VouchaApiClient
{
  public Task<TopicExperienceSummaryResponse> FetchTopicExperienceSummaryAsync(
      string topicIdOrSlug,
      CancellationToken cancellationToken = default) =>
      SendAsync<TopicExperienceSummaryResponse>(
          VouchaApiEndpoints.TopicExperienceSummary(topicIdOrSlug), cancellationToken);
}
