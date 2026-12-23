using Voucha.Client.Core.Api;

namespace Voucha.Client.Core.Communities;

public sealed partial class CommunityDetailViewModel
{
  // Whatever sets the screen's error next clears this.
  private bool errorIsFromRuleUpdate;

  /// <summary>
  /// Sends only what changes. The text is left out when the rule says this viewer cannot edit it,
  /// and a null text leaves it alone. A blank text is refused, with the action too.
  /// </summary>
  public Task<bool> UpdateAgentPromptAsync(
      string promptId,
      string? prompt = null,
      string? automodAction = null,
      CancellationToken cancellationToken = default) =>
      WriteAgentPromptAsync(promptId, prompt, automodAction, null, cancellationToken);

  /// <summary>
  /// Updates from the rule's text field, which hears when a write of its text starts and ends. A box
  /// the person cleared sends nothing.
  /// </summary>
  public Task<bool> SaveAgentPromptAsync(
      string promptId,
      CommunityRuleTextEdit text,
      string? automodAction,
      CancellationToken cancellationToken = default)
  {
    ArgumentNullException.ThrowIfNull(text);
    if (text.RefuseCleared())
    {
      DropRuleUpdateError();
      return Task.FromResult(false);
    }
    return WriteAgentPromptAsync(promptId, text.Edited, automodAction, text.Writing, cancellationToken);
  }

  private Task<bool> WriteAgentPromptAsync(
      string promptId,
      string? prompt,
      string? automodAction,
      Func<Action<bool>>? writing,
      CancellationToken cancellationToken)
  {
    var rule = AgentPrompts.FirstOrDefault(item => item.Id == promptId);
    if (prompt is not null && string.IsNullOrWhiteSpace(prompt) && rule is not { CanEditText: false })
      return Task.FromResult(false);
    var saved = rule is null ? null : CommunityRuleTextEdit.Lines(rule.Prompt).Trim();
    var text = prompt is null || rule is { CanEditText: false } ||
        CommunityRuleTextEdit.Lines(prompt).Trim() == saved
        ? null
        : prompt.Trim();
    var action = CommunityRuleActions.IsSelectable(automodAction) && automodAction != rule?.AutomodAction
        ? automodAction
        : null;
    if (text is null && action is null) return Task.FromResult(false);

    return MutateAgentPromptAsync(
        () => WriteRuleAsync(promptId, service.UpdateAgentPromptAsync(
            communityIdOrSlug,
            promptId,
            new CommunityAgentPromptUpdateRequest(text, action),
            cancellationToken)),
        cancellationToken,
        applyWrite: () => ApplySavedRule(promptId, text, action),
        writing: text is null ? null : writing,
        isRuleUpdate: true);
  }

  // An earlier update's error would read as the refused one's.
  private void DropRuleUpdateError()
  {
    if (!errorIsFromRuleUpdate) return;
    ErrorMessage = null;
    CompleteLoad();
  }

  // A committed write ends the rule's result, even when the moderator has moved on before it answered.
  private async Task WriteRuleAsync(string promptId, Task write)
  {
    await write.ConfigureAwait(true);
    if (promptId == simulationRuleId) ForgetRuleSimulation();
  }

  // The write is committed even when the refresh after it fails, so the cached rule takes it now.
  private void ApplySavedRule(string promptId, string? text, string? action)
  {
    AgentPrompts = AgentPrompts.Select(rule => rule.Id == promptId
        ? rule with { Prompt = text ?? rule.Prompt, AutomodAction = action ?? rule.AutomodAction }
        : rule).ToArray();
    ApplyAgentPromptRows();
    OnPropertyChanged(nameof(AgentPrompts));
  }
}
