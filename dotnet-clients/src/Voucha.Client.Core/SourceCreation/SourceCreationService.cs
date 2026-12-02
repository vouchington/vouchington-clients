using Voucha.Client.Core.Api;
using System.Text.Json.Serialization;

namespace Voucha.Client.Core.SourceCreation;

public interface ISourceCreationService
{
  Uri ApiOrigin { get; }
  Task<RssFeedImportSubmission> CreateAsync(Uri url, CancellationToken token);
  Task<CreatedSourceDetail> ResolveAsync(string feedId, CancellationToken token);
  Task<RssFeedImportStatus> ReadAsync(string importId, CancellationToken token);
}

public sealed class SourceCreationService(VouchaApiClient client) : ISourceCreationService
{
  public Uri ApiOrigin => client.ApiOrigin;
  public Task<RssFeedImportSubmission> CreateAsync(Uri url, CancellationToken token) =>
      client.SendAsync<RssFeedImportSubmission>(VouchaApiEndpoints.CreateSource(new(url, true)), token);
  public Task<CreatedSourceDetail> ResolveAsync(string feedId, CancellationToken token) =>
      client.FetchRssFeedDetailAsync(feedId, token);
  public Task<RssFeedImportStatus> ReadAsync(string importId, CancellationToken token) =>
      client.RssFeedImportStatusAsync(importId, token);
}

public sealed record CreatedSourceDetail(string Id, [property: JsonPropertyName("topic_id")] string? TopicId);
public sealed record CreatedSourceResponse([property: JsonPropertyName("rss_feed")] CreatedSourceDetail RssFeed);
