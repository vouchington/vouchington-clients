namespace Voucha.Client.Core.Api;

/// <summary>Who a warning is for. A request names a person or a report, never both.</summary>
public sealed record WarningTarget
{
  private WarningTarget(string? userId, string? reportId)
  {
    UserId = userId;
    ReportId = reportId;
  }

  public string? UserId { get; }

  public string? ReportId { get; }

  public static WarningTarget User(string userId)
  {
    ArgumentException.ThrowIfNullOrWhiteSpace(userId);
    return new(userId, null);
  }

  public static WarningTarget Report(string reportId)
  {
    ArgumentException.ThrowIfNullOrWhiteSpace(reportId);
    return new(null, reportId);
  }
}
