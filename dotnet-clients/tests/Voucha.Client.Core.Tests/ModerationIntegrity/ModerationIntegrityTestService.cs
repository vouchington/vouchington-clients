using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Tests.Api;
using Voucha.Client.Core.ModerationIntegrity;

namespace Voucha.Client.Core.Tests.ModerationIntegrity;

internal sealed class ModerationIntegrityTestService : IModerationIntegrityService
{
  public Func<IntegrityFlagStatus, string?, CancellationToken, Task<ReportIntegrityFlagsResponse>>
      FetchReports
  { get; set; } = (_, _, _) => throw new InvalidOperationException("Unexpected report fetch.");
  public Func<string, CancellationToken, Task<ReportIntegrityFlagResponse>> DismissReport { get; set; } =
      (_, _) => throw new InvalidOperationException("Unexpected report dismissal.");
  public Func<string, CancellationToken, Task<ReportIntegrityFlagResponse>> FetchReport { get; set; } =
      (_, _) => throw new InvalidOperationException("Unexpected report reload.");
  public Func<string, CancellationToken, Task<ReportIntegrityPenaltyResponse>> PenalizeReporters { get; set; } =
      (_, _) => throw new InvalidOperationException("Unexpected report penalty.");
  public Func<IntegrityPenaltyStatus, string?, CancellationToken, Task<ReportIntegrityPenaltiesResponse>> FetchReportPenalties { get; set; } =
      (_, _, _) => throw new InvalidOperationException("Unexpected report penalty fetch.");
  public Func<string, CancellationToken, Task<ReportAbusePenaltyResponse>> FetchReportPenalty { get; set; } =
      (_, _) => throw new InvalidOperationException("Unexpected report penalty reload.");
  public Func<string, CancellationToken, Task<ReportAbusePenaltyResponse>> RevokeReportPenalty { get; set; } =
      (_, _) => throw new InvalidOperationException("Unexpected report penalty revocation.");
  public List<(IntegrityFlagStatus Status, string? After)> ReportFetches { get; } = [];
  public int ReportDismissals { get; private set; }
  public int ReportPenalties { get; private set; }
  public Task<ReportIntegrityFlagsResponse> FetchReportFlagsAsync(
      IntegrityFlagStatus status, string? after = null, int limit = 25,
      CancellationToken cancellationToken = default)
  {
    ReportFetches.Add((status, after));
    return FetchReports(status, after, cancellationToken);
  }

  public Task<ReportIntegrityFlagResponse> DismissReportFlagAsync(
      string flagId, CancellationToken cancellationToken = default)
  {
    ReportDismissals++;
    return DismissReport(flagId, cancellationToken);
  }

  public Task<ReportIntegrityFlagResponse> FetchReportFlagAsync(
      string flagId, CancellationToken cancellationToken = default) =>
      FetchReport(flagId, cancellationToken);

  public Task<ReportIntegrityPenaltyResponse> PenalizeReportersAsync(
      string flagId, CancellationToken cancellationToken = default)
  {
    ReportPenalties++;
    return PenalizeReporters(flagId, cancellationToken);
  }


  public Task<ReportIntegrityPenaltiesResponse> FetchReportPenaltiesAsync(
      IntegrityPenaltyStatus status, string? after = null, int limit = 25,
      CancellationToken cancellationToken = default) =>
      FetchReportPenalties(status, after, cancellationToken);

  public Task<ReportAbusePenaltyResponse> FetchReportPenaltyAsync(
      string penaltyId, CancellationToken cancellationToken = default) =>
      FetchReportPenalty(penaltyId, cancellationToken);

  public Task<ReportAbusePenaltyResponse> RevokeReportPenaltyAsync(
      string penaltyId, CancellationToken cancellationToken = default) =>
      RevokeReportPenalty(penaltyId, cancellationToken);

  public static ReportIntegrityFlag ReportFlag(
      string id,
      string? resolution = null,
      string? postId = "post-1",
      string? userId = null,
      string? hostnameId = null,
      DateTimeOffset? resolvedAt = null,
      string? resolvedById = null) =>
      JsonSerializer.Deserialize<ReportIntegrityFlagsResponse>(
          ApiFixtureLoader.LoadResponse("native.moderation.report-integrity.default"), VouchaApiJson.Options)!.Results[0] with
      {
        Id = id,
        PostId = postId,
        ReportedUserId = userId,
        HostnameId = hostnameId,
        ResolvedAt = resolvedAt,
        ResolvedById = resolvedById,
        Resolution = resolution,
      };

  public static ReportIntegrityFlagsResponse ReportPage(
      IReadOnlyList<ReportIntegrityFlag> flags,
      string? cursor = null,
      bool hasMore = false) =>
      new(flags, new PageInfo(cursor, hasMore, flags.FirstOrDefault()?.Id));

}
