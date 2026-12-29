using Voucha.Client.Core.Api;

namespace Voucha.Client.Core.Topics;

public interface ITopicsService
{
  Task<TopicSearchResponse> SearchAsync(
      string query,
      CancellationToken cancellationToken = default);

  Task<TopicResponse> FetchTopicAsync(
      string topicIdOrSlug,
      CancellationToken cancellationToken = default);

  Task<TopicResponse> FetchTopicHierarchyAsync(
      string topicIdOrSlug, TopicHierarchySide side, string after, CancellationToken cancellationToken = default) =>
      Task.FromException<TopicResponse>(new NotSupportedException());

  Task<TopicFollowContextResponse> FetchTopicFollowContextAsync(
      string topicIdOrSlug,
      string? after = null,
      CancellationToken cancellationToken = default) =>
      Task.FromException<TopicFollowContextResponse>(
          new NotSupportedException("Topic follow context is not implemented by this topics service."));

  Task<TopicMutationResponse> CreateTopicAsync(
      CreateTopicRequest request,
      CancellationToken cancellationToken = default);

  Task<TopicMutationResponse> UpdateTopicAsync(
      string topicIdOrSlug,
      UpdateTopicBody body,
      CancellationToken cancellationToken = default);

  Task<RssFeedsResponse> FetchRssFeedsForTopicAsync(
      string topicId,
      RssFeedEnabledFilter? enabled = null,
      CancellationToken cancellationToken = default);

  Task FollowTopicAsync(
      string topicId,
      CancellationToken cancellationToken = default);

  Task UnfollowTopicAsync(
      string topicId,
      CancellationToken cancellationToken = default);

  Task FollowSourceAsync(
      string rssFeedId,
      CancellationToken cancellationToken = default);

  Task UnfollowSourceAsync(
      string rssFeedId,
      CancellationToken cancellationToken = default);

  Task UpdateSourceAsync(
      string rssFeedId,
      UpdateRssFeedBody body,
      CancellationToken cancellationToken = default);

  Task<ListResponse<TopicAlias>> FetchTopicAliasesAsync(
      string topicId,
      string? after = null,
      int? limit = null,
      CancellationToken cancellationToken = default);

  Task<ListResponse<TopicAdditionalHostname>> FetchTopicAdditionalHostnamesAsync(
      string topicId,
      string? after = null,
      int? limit = null,
      CancellationToken cancellationToken = default);

  Task CreateTopicAliasesAsync(
      string topicId,
      CreateTopicAliasesBody body,
      CancellationToken cancellationToken = default);

  Task DeleteTopicAliasAsync(
      string topicId,
      string aliasId,
      CancellationToken cancellationToken = default);

  Task LinkTopicAliasAsync(
      string topicId,
      string aliasId,
      CancellationToken cancellationToken = default) =>
      Task.FromException(new NotSupportedException("Linking a topic alias is not implemented by this topics service."));

  Task<TopicAdditionalHostnameResponse> CreateTopicAdditionalHostnameAsync(
      string topicId,
      string hostname,
      CancellationToken cancellationToken = default);

  Task DeleteTopicAdditionalHostnameAsync(
      string topicId,
      string hostnameId,
      CancellationToken cancellationToken = default);

  Task<TopicMergeResponse> MergeTopicAliasesAsync(
      string sourceTopicId,
      string destinationIdOrSlug,
      CancellationToken cancellationToken = default);

  Task<TopicMergeResponse> FetchTopicMergeStatusAsync(
      string sourceTopicId,
      string operationId,
      CancellationToken cancellationToken = default) =>
      Task.FromException<TopicMergeResponse>(
          new NotSupportedException("Topic merge status is not implemented by this topics service."));

  Task VoteTopicAsync(
      string topicId,
      ElectionVoteChoice choice,
      CancellationToken cancellationToken = default) =>
      Task.FromException(new NotSupportedException("Semantic topic voting is not implemented by this topics service."));

  Task ClearTopicVoteAsync(string topicId, CancellationToken cancellationToken = default) =>
      Task.FromException(new NotSupportedException("Clearing a topic vote is not implemented by this topics service."));
}
