using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Support;

namespace Voucha.Client.Core.Communities;

/// <summary>
/// A dry run of one rule over recently approved posts. It saves nothing. The result belongs to the
/// chosen rule, the community and the account, and is dropped when any of them changes.
/// </summary>
public sealed partial class CommunityDetailViewModel
{
  /// <summary>The server's limits on the changed text, the time window and the sample.</summary>
  public const int SimulationTextMaxLength = 10_000;
  public const int SimulationMaxLimit = 50;
  public static IReadOnlyList<int> SimulationWindowHours { get; } = [24, 168, 720];

  private string simulationRuleId = string.Empty;
  private int simulationRevision;
  private object? simulationRun;

  public CommunityAutomodSimulation? RuleSimulation { get; private set; }

  public bool IsSimulatingRule => simulationRun is not null;

  /// <summary>The community and account that typed options belong to.</summary>
  public string SimulationScope => $"{communityIdOrSlug}\n{sessionStore?.Current.Identity?.Id}";

  public void ChooseSimulationRule(string? ruleId)
  {
    var chosen = ruleId?.Trim() ?? string.Empty;
    if (chosen == simulationRuleId) return;
    simulationRuleId = chosen;
    ForgetRuleSimulation();
  }

  /// <summary>Whether a run can start. A null limit takes the server's default.</summary>
  public bool CanSimulateRule(string? text, int? limit) =>
      !IsSimulatingRule && !agentPromptDisposed && simulationRuleId.Length > 0 &&
      (text?.Trim().Length ?? 0) <= SimulationTextMaxLength &&
      limit is null or (>= 1 and <= SimulationMaxLimit);

  public async Task<bool> SimulateRuleAsync(
      string? text,
      int windowHours,
      int? limit,
      CancellationToken cancellationToken = default)
  {
    var session = Volatile.Read(ref agentPromptSessionRevision);
    if (!CanSimulateRule(text, limit) || !SimulationWindowHours.Contains(windowHours) ||
        !AcceptsAgentPromptSession(session)) return false;
    var community = communityIdOrSlug;
    var context = Volatile.Read(ref communityContextRevision);
    var owner = sessionStore?.Current.Identity?.Id;
    var section = SelectedSection;
    ForgetRuleSimulation();
    var revision = simulationRevision;
    bool IsCurrent() => revision == simulationRevision && IsCurrentAgentPromptContext(community, context, owner, section, session);
    var request = new CommunityAutomodSimulationRequest(simulationRuleId, ChangedRuleText(text), windowHours, limit);
    var run = simulationRun = new object();
    OnPropertyChanged(nameof(IsSimulatingRule));
    if (!IsLoading)
    {
      ErrorMessage = null;
      State = LoadState.Loaded;
    }

    try
    {
      var result = await service.SimulateAutomodAsync(community, request, cancellationToken).ConfigureAwait(true);
      if (!IsCurrent()) return false;
      RuleSimulation = result;
      OnPropertyChanged(nameof(RuleSimulation));
      return true;
    }
    catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or JsonException ||
        (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
    {
      if (IsCurrent())
      {
        ErrorMessage = ex.Message;
        State = LoadState.Error;
      }
      return false;
    }
    finally
    {
      if (ReferenceEquals(simulationRun, run))
      {
        simulationRun = null;
        OnPropertyChanged(nameof(IsSimulatingRule));
      }
    }
  }

  // Null leaves the request on the saved text.
  private string? ChangedRuleText(string? text)
  {
    var typed = CommunityRuleTextEdit.Lines(text).Trim();
    var rule = AgentPrompts.FirstOrDefault(item => item.Id == simulationRuleId);
    return typed.Length == 0 || (rule is not null && typed == CommunityRuleTextEdit.Lines(rule.Prompt).Trim())
        ? null
        : typed;
  }

  /// <summary>Drops the result and makes a run still waiting arrive too late.</summary>
  public void ForgetRuleSimulation()
  {
    simulationRevision++;
    if (RuleSimulation is null) return;
    RuleSimulation = null;
    OnPropertyChanged(nameof(RuleSimulation));
  }

  // The community or account changed, so a run still waiting no longer holds up the next one.
  private void ResetRuleSimulation()
  {
    ForgetRuleSimulation();
    if (simulationRun is null) return;
    simulationRun = null;
    OnPropertyChanged(nameof(IsSimulatingRule));
  }
}
