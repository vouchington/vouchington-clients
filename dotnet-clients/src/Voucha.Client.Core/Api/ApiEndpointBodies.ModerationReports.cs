using System.Text.Json.Serialization;

namespace Voucha.Client.Core.Api;

public sealed record ResolveModerationReportBody(
    [property: JsonPropertyName("status")] ModerationReportResolution Status);

public sealed record ResolveCommunityModerationReportBody(
    [property: JsonPropertyName("status")] string Status);

public sealed record IssueAdminWarningRequest(
    [property: JsonIgnore] WarningTarget Target,
    [property: JsonPropertyName("reason")] string Reason,
    [property: JsonPropertyName("publicMessage")] string? PublicMessage = null,
    [property: JsonPropertyName("resolveReport")] bool? ResolveReport = null)
{
  [JsonPropertyName("userId")]
  public string? UserId => Target.UserId;

  [JsonPropertyName("reportId")]
  public string? ReportId => Target.ReportId;

  public void Validate()
  {
    ArgumentNullException.ThrowIfNull(Target);
    ArgumentException.ThrowIfNullOrWhiteSpace(Reason);
    if (Reason.Length > 1_000)
    {
      throw new ArgumentOutOfRangeException(nameof(Reason), "Warning reason must be 1,000 characters or fewer.");
    }
    if (PublicMessage?.Length > 2_000)
    {
      throw new ArgumentOutOfRangeException(nameof(PublicMessage), "Public message must be 2,000 characters or fewer.");
    }
  }
}
