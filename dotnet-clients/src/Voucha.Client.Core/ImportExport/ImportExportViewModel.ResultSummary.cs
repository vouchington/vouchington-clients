using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.ImportExport;

public sealed partial class ImportExportViewModel
{
  /// <summary>Outcome counts for a finished source import, or a topic import with refused rows.</summary>
  public string? ResultSummary
  {
    get
    {
      if (IsSources)
      {
        // The server counts relation-limit refusals inside FailedRows.
        return Progress is { } summary && summary.IsTerminal()
            ? SummaryText(summary.CompletedRows, summary.FailedRows - summary.SkippedRows, summary.SkippedRows)
            : null;
      }

      var refused = Results.Count(result => result.IsRelationLimitRefusal());
      if (refused == 0) return null;
      var failed = Results.Count(result => result.IsTerminalFailure() && !result.IsRelationLimitRefusal());
      return SummaryText(Results.Count - failed - refused, failed, refused);
    }
  }

  private string SummaryText(int completed, int failed, int skipped)
  {
    var result = localization.Format(
        UiMessageKey.SharedRelationLimitImportResult,
        ("completed", UiText.Number(completed)),
        ("failed", UiText.Number(failed)),
        ("skipped", UiText.Number(skipped)));
    return skipped == 0
        ? result
        : $"{result} {localization.Format(UiMessageKey.SharedRelationLimitImportSkipped, ("count", UiText.Number(skipped)))}";
  }
}
