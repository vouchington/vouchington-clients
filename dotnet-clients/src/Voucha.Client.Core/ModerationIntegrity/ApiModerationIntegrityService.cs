using Voucha.Client.Core.Api;

namespace Voucha.Client.Core.ModerationIntegrity;

public sealed class ApiModerationIntegrityService(VouchaApiClient client)
    : IModerationIntegrityService, IIntegrityPenaltyReviewService
{
  public Task<ReportIntegrityFlagsResponse> FetchReportFlagsAsync(
      IntegrityFlagStatus status,
      string? after = null,
      int limit = 25,
      CancellationToken cancellationToken = default) =>
      client.FetchReportIntegrityFlagsAsync(status, after, limit, cancellationToken);

  public Task<ReportIntegrityFlagResponse> DismissReportFlagAsync(
      string flagId,
      CancellationToken cancellationToken = default) =>
      client.ResolveReportIntegrityFlagAsync(
          flagId,
          ReportIntegrityPatchResolution.Dismissed,
          cancellationToken);

  public Task<ReportIntegrityFlagResponse> FetchReportFlagAsync(
      string flagId, CancellationToken cancellationToken = default) =>
      client.FetchReportIntegrityFlagAsync(flagId, cancellationToken);

  public Task<ReportIntegrityPenaltyResponse> PenalizeReportersAsync(
      string flagId,
      CancellationToken cancellationToken = default) =>
      client.ApplyReportIntegrityPenaltyAsync(flagId, cancellationToken);

  public Task<ReportIntegrityPenaltiesResponse> FetchReportPenaltiesAsync(
      IntegrityPenaltyStatus status, string? after = null, int limit = 25,
      CancellationToken cancellationToken = default) =>
      client.FetchReportIntegrityPenaltiesAsync(
          status, after, limit, cancellationToken: cancellationToken);

  public Task<ReportAbusePenaltyResponse> FetchReportPenaltyAsync(
      string penaltyId, CancellationToken cancellationToken = default) =>
      client.FetchReportIntegrityPenaltyAsync(penaltyId, cancellationToken);

  public Task<ReportAbusePenaltyResponse> RevokeReportPenaltyAsync(
      string penaltyId, CancellationToken cancellationToken = default) =>
      client.RevokeReportIntegrityPenaltyAsync(penaltyId, cancellationToken);

  public Task<ReportIntegrityPenaltiesResponse> FetchReportPenaltyReviewsDueAsync(
      string? after = null, int limit = 25, CancellationToken cancellationToken = default) =>
      client.FetchReportIntegrityPenaltyReviewsDueAsync(after, limit, cancellationToken);

  public Task<ReportAbusePenaltyResponse> ReviewReportPenaltyAsync(
      string penaltyId, CancellationToken cancellationToken = default) =>
      client.ReviewReportIntegrityPenaltyAsync(penaltyId, cancellationToken);
}
