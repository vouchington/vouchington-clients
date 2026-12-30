using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Support;

namespace Voucha.Client.Core.Communities;

public sealed partial class CommunityDetailViewModel
{
  // The shared session observer invalidates the queue on every change in identity or roles.
  public long ModerationAccessRevision => Volatile.Read(ref agentPromptSessionRevision);

  private readonly record struct ReportAccount(string? Name, string? Username, bool? Deleted)
  {
    public UiText Label => Deleted == true ? UiText.Localized(UiMessageKey.SharedUserDeletedUser) :
        AccountNames.Named(Name?.Trim(), Username?.Trim()) ?? UiText.Localized(UiMessageKey.SharedUserUnnamedUser);
  }

  private readonly record struct MatchScore(decimal Value, IUiLocalization Localization)
  {
    public override string ToString() => Localization.FormatPercent(Value);
  }

  private CommunityModerationRow QueueRow(CommunityModerationQueueEntry entry)
  {
    var row = CommunityModerationRow.FromQueueEntry(entry);
    if (row.ReportId is null) return row;
    return row with
    {
      ReportLocalization = localization,
      StaffIdentities = ReportIdentities(
          new(entry.ReporterDisplayName, entry.ReporterUsername, entry.ReporterIsDeleted),
          new(entry.ResolverDisplayName, entry.ResolverUsername, entry.ResolverIsDeleted),
          entry.CommunityBanEvasion),
    };
  }

  private UiText? ReportIdentities(ReportAccount reporter, ReportAccount resolver, JsonElement? context)
  {
    if (!HasDurableSiteModerationRole || !IsCurrentAgentPromptSession) return null;
    List<UiText> lines = [];
    if (reporter.Deleted.HasValue)
      lines.Add(UiText.Localized(UiMessageKey.NativeSwiftModerationReportsReporter,
          ("reporter", reporter.Label)));
    if (resolver.Deleted.HasValue)
      lines.Add(UiText.Localized(UiMessageKey.NativeDotnetModerationRebasedResolvedBy,
          ("actor", resolver.Label)));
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
      lines.Add(UiText.Localized(UiMessageKey.NativeDotnetModerationRebasedBanEvasionDetail,
          ("community", UiText.UserContent(community)), ("score", new MatchScore(value, localization)), ("source", account.Label)));
    }
    return lines.Count == 0 ? null : UiText.Joined(Environment.NewLine, lines);
  }

  private static string? TextField(JsonElement source, string key) =>
      source.TryGetProperty(key, out var field) && field.ValueKind == JsonValueKind.String ? field.GetString() : null;

  private void ClearReportRows()
  {
    ModerationRows = [];
    Moderation = [];
  }

  private void InvalidateReportIdentities()
  {
    pendingReportPages.Reset();
    // Other sections share this model and must not redraw in response to a hidden queue.
    if (SelectedSection != CommunityDetailSurfaceSection.Moderation)
    {
      ModerationRows = [];
      return;
    }
    ClearReportRows();
    OnPropertyChanged(nameof(ModerationRows));
    NotifyPendingReportPagination();
    InvalidateCommunityListRequests();
    SetCommunityContinuation(null);
  }
}
