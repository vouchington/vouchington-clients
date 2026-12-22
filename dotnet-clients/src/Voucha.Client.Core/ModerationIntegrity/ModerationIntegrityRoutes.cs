namespace Voucha.Client.Core.ModerationIntegrity;

public enum ModerationIntegrityRouteKind
{
  ReportFlags,
  ReportPenalties,
}

public static class ModerationIntegrityRoutes
{
  public static bool TryResolve(string? path, out ModerationIntegrityRouteKind kind)
  {
    kind = path switch
    {
      "/report-integrity/flags" => ModerationIntegrityRouteKind.ReportFlags,
      "/report-integrity/penalties" => ModerationIntegrityRouteKind.ReportPenalties,
      _ => default,
    };
    return path is "/report-integrity/flags" or "/report-integrity/penalties";
  }
}
