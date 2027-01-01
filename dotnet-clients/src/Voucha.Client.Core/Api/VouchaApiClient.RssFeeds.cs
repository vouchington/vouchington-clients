using Voucha.Client.Core.SourceCreation;

namespace Voucha.Client.Core.Api;

public sealed partial class VouchaApiClient
{
  public Task<RssFeedItemsFeedResponse> FetchRssFeedItemsAsync(
      FetchRssFeedItemsRequest request,
      CancellationToken cancellationToken = default)
  {
    var requiredRequest = Require(request);
    return SendAsync<RssFeedItemsFeedResponse>(
          VouchaApiEndpoints.RssFeedItems(
              requiredRequest.FeedType,
              requiredRequest.After,
              requiredRequest.Limit,
              requiredRequest.MediaType,
              hasHackerNewsReferences: requiredRequest.HasHackerNewsReferences,
              read: requiredRequest.Read),
          cancellationToken);
  }

  public Task<RssFeedItemsFeedResponse> FetchAllRssFeedItemsAsync(
      string? after = null,
      int limit = 20,
      string? mediaType = null,
      bool? hasHackerNewsReferences = null,
      bool? read = null,
      CancellationToken cancellationToken = default) =>
      SendAsync<RssFeedItemsFeedResponse>(
          VouchaApiEndpoints.AllRssFeedItems(after, limit, mediaType, hasHackerNewsReferences, read),
          cancellationToken);

  public Task<RssFeedsResponse> FetchRssFeedsAsync(
      FetchRssFeedsRequest? request = null,
      CancellationToken cancellationToken = default)
  {
    var fetchRequest = request ?? new FetchRssFeedsRequest();
    return SendAsync<RssFeedsResponse>(
          VouchaApiEndpoints.AllRssFeeds(
              fetchRequest.FeedType,
              fetchRequest.After,
              fetchRequest.Limit,
              fetchRequest.Category),
          cancellationToken);
  }

  public Task<RssFeedsResponse> FetchRssFeedsAsync(CancellationToken cancellationToken) =>
      FetchRssFeedsAsync(null, cancellationToken);

  public Task<RssFeedsResponse> FetchUserRssFeedsAsync(
      FetchUserRssFeedsRequest request,
      CancellationToken cancellationToken = default)
  {
    var requiredRequest = Require(request);
    return SendAsync<RssFeedsResponse>(
          VouchaApiEndpoints.UserRssFeeds(
              requiredRequest.UserId,
              requiredRequest.ListType,
              requiredRequest.FeedType,
              requiredRequest.After,
              requiredRequest.Limit),
          cancellationToken);
  }

  internal async Task<CreatedSourceDetail> FetchRssFeedDetailAsync(
      string rssFeedId, CancellationToken cancellationToken) =>
      (await SendAsync<CreatedSourceResponse>(
          VouchaApiEndpoints.RssFeedDetail(rssFeedId), cancellationToken).ConfigureAwait(false)).RssFeed;

  public Task<RssFeedCrawlsResponse> FetchRssFeedCrawlsAsync(
      string rssFeedId,
      string? after = null,
      int limit = 25,
      CancellationToken cancellationToken = default) =>
      SendAsync<RssFeedCrawlsResponse>(
          VouchaApiEndpoints.RssFeedCrawls(rssFeedId, after, limit),
          cancellationToken);

  public Task<RssFeedCrawlResponse> FetchRssFeedCrawlAsync(
      string rssFeedId,
      string crawlId,
      CancellationToken cancellationToken = default) =>
      SendAsync<RssFeedCrawlResponse>(
          VouchaApiEndpoints.RssFeedCrawl(rssFeedId, crawlId),
          cancellationToken);
}
