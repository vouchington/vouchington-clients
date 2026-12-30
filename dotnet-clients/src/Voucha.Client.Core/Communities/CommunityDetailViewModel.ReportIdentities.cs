using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Moderation;

namespace Voucha.Client.Core.Communities;

public sealed partial class CommunityDetailViewModel
{
  private readonly record struct ReportAccount(string? Name, string? Username, bool? Deleted)
  {
    public string Label(IUiLocalization localization) => ModerationLabels.Person(Name, Username, localization, Deleted);
  }

  private CommunityModerationRow QueueRow(CommunityModerationQueueEntry entry)
  {
    var row = CommunityModerationRow.FromQueueEntry(entry);
    if (row.ReportId is null) return row;
    return row with
    {
      StaffIdentities = ReportIdentities(
          new(entry.ReporterDisplayName, entry.ReporterUsername, entry.ReporterIsDeleted),
          new(entry.ResolverDisplayName, entry.ResolverUsername, entry.ResolverIsDeleted),
          entry.CommunityBanEvasion),
    };
  }

  private string? ReportIdentities(ReportAccount reporter, ReportAccount resolver, JsonElement? context)
  {
    if (!HasDurableSiteModerationRole || !IsCurrentAgentPromptSession) return null;
    List<string> lines = [];
    if (reporter.Deleted.HasValue)
      lines.Add(localization.Resolve(UiText.Localized(UiMessageKey.NativeSwiftModerationReportsReporter,
          ("reporter", reporter.Label(localization)))));
    if (resolver.Deleted.HasValue)
      lines.Add(localization.Resolve(UiText.Localized(UiMessageKey.NativeDotnetModerationRebasedResolvedBy,
          ("actor", resolver.Label(localization)))));
    // Community moderators only receive the community reference. Do not infer an account from it.
    if (context is { ValueKind: JsonValueKind.Object } source &&
        source.TryGetProperty("source_is_deleted", out var deleted) &&
        deleted.ValueKind is JsonValueKind.True or JsonValueKind.False &&
        TextField(source, "community_slug") is { } community &&
        source.TryGetProperty("score", out var score) && score.ValueKind == JsonValueKind.Number &&
        score.TryGetDecimal(out var value) && value is >= 0 and <= 1)
    {
      var account = new ReportAccount(TextField(source, "source_display_name"),
          TextField(source, "source_username"), deleted.GetBoolean());
      lines.Add(localization.Resolve(UiText.Localized(UiMessageKey.NativeDotnetModerationRebasedBanEvasionDetail,
          ("community", community), ("score", localization.FormatPercent(value)), ("source", account.Label(localization)))));
    }
    return lines.Count == 0 ? null : string.Join(Environment.NewLine, lines);
  }

  private static string? TextField(JsonElement source, string key) =>
      source.TryGetProperty(key, out var field) && field.ValueKind == JsonValueKind.String ? field.GetString() : null;

  private void InvalidateReportIdentities()
  {
    ModerationRows = [];
    OnPropertyChanged(nameof(ModerationRows));
    InvalidatePendingReportRequests();
    if (SelectedSection != CommunityDetailSurfaceSection.Moderation) return;
    InvalidateCommunityListRequests();
    SetCommunityContinuation(null);
    Moderation = [];
    OnPropertyChanged(nameof(Moderation));
  }
}
