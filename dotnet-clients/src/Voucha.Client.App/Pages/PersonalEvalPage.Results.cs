using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.App.Pages;

public sealed partial class PersonalEvalPage
{
  private void Results(PersonalEvalOptions options)
  {
    if (model.Suites.Count == 0) Copy(UiMessageKey.ExtractedCommunitiesPersonalEvalsEmpty);
    foreach (var suite in model.Suites)
    {
      Value(UiText.ProtocolValue(suite.Id));
      if (suite.Preview is { } preview) Value(UiText.Verbatim(preview));
      Add("cases", UiMessageKey.EvalsCases, () => model.LoadCasesAsync(suite.Id));
      if (model.Selected == suite.Id) Cases(suite.Id);
      foreach (var key in options.Keys)
      {
        if (!key.Supports(suite) || !options.Models.TryGetValue(key.Provider, out var name)) continue;
        Value(UiText.Joined(" · ", [
            UiText.ProtocolValue(key.Provider), UiText.Verbatim(key.LastFour), UiText.Verbatim(name),
        ]));
        if (name != suite.Production)
          Value(UiText.Localized(UiMessageKey.ExtractedCommunitiesPersonalEvalsWarning,
              ("model", UiText.Verbatim(name)), ("production", UiText.Verbatim(suite.Production))));
        Add("run", UiText.Localized(UiMessageKey.ExtractedCommunitiesPersonalEvalsRun,
            ("number", UiText.ProtocolValue(suite.Id))), () => model.RunAsync(suite.Id, key.Id));
      }
    }
    if (model.MoreSuites) Add("older", UiMessageKey.ExtractedCommunitiesPersonalEvalsOlder,
        () => model.RefreshAsync(older: true));
    if (options.Runs.Count > 0) Copy(UiMessageKey.ExtractedCommunitiesPersonalEvalsHistory);
    foreach (var run in options.Runs)
    {
      RunLabel(run.Id);
      Value(UiText.Joined(" · ", [UiText.Verbatim(run.Model), Status(run.Status)]));
      Value(UiText.Localized(UiMessageKey.ExtractedCommunitiesPersonalEvalsTotals,
          ("suite", UiText.ProtocolValue(run.SetId)), ("passed", UiText.Number(run.Passed)),
          ("failed", UiText.Number(run.Failed)), ("errors", UiText.Number(run.Errors))));
    }
  }

  private void RunLabel(string id) =>
      Value(UiText.Localized(UiMessageKey.ExtractedCommunitiesPersonalEvalsRunId, ("id", UiText.ProtocolValue(id))));

  private void Cases(string id)
  {
    if (model.Cases.Count == 0) Copy(UiMessageKey.EvalsNoCasesYet);
    foreach (var item in model.Cases)
    {
      Value(UiText.ProtocolValue(item.Id));
      if (item.SourceDeletedAt is null && item.InputSnapshot.ValueKind == JsonValueKind.Object &&
          item.InputSnapshot.TryGetProperty("body", out var body) && body.ValueKind == JsonValueKind.String)
        Value(UiText.Verbatim(body.GetString()!));
      if (item.SkipReason is null) continue;
      Copy(UiMessageKey.EvalsNotRunning);
      if (item.SkipReason == "source_deleted") Copy(UiMessageKey.EvalsNotRunningSourceDeleted);
      if (item.SkipReason == "rule_action_changed") Copy(UiMessageKey.EvalsNotRunningRuleActionChanged);
    }
    if (model.MoreCases) Add("older-cases", UiMessageKey.EvalsOlderCases, () => model.LoadCasesAsync(id, older: true));
  }

  private static UiText Status(string status) => status switch
  {
    "queued" => UiText.Localized(UiMessageKey.ExtractedCommunitiesPersonalEvalsQueued),
    "running" => UiText.Localized(UiMessageKey.ExtractedCommunitiesPersonalEvalsRunning),
    "completed" => UiText.Localized(UiMessageKey.ExtractedCommunitiesPersonalEvalsCompleted),
    "failed" => UiText.Localized(UiMessageKey.ExtractedCommunitiesPersonalEvalsRunFailed),
    "cancelled" => UiText.Localized(UiMessageKey.ExtractedCommunitiesPersonalEvalsCancelled),
    _ => UiText.ProtocolValue(status),
  };
}
