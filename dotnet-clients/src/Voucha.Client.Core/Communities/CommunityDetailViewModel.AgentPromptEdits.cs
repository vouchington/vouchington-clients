using Voucha.Client.Core.Api;

namespace Voucha.Client.Core.Communities;

public sealed partial class CommunityDetailViewModel
{
  /// <summary>
  /// Sends only what changes. The text is left out when the rule says this viewer cannot edit it.
  /// </summary>
  public Task<bool> UpdateAgentPromptAsync(
      string promptId,
      string? prompt = null,
      string? automodAction = null,
      CancellationToken cancellationToken = default)
  {
    var rule = AgentPrompts.FirstOrDefault(item => item.Id == promptId);
    var text = string.IsNullOrWhiteSpace(prompt) || rule is { CanEditText: false } || prompt.Trim() == rule?.Prompt
        ? null
        : prompt;
    var action = CommunityRuleActions.IsSelectable(automodAction) && automodAction != rule?.AutomodAction
        ? automodAction
        : null;
    if (text is null && action is null) return Task.FromResult(false);

    return MutateAgentPromptAsync(
        async () =>
        {
          await service.UpdateAgentPromptAsync(
              communityIdOrSlug,
              promptId,
              new CommunityAgentPromptUpdateRequest(text, action),
              cancellationToken).ConfigureAwait(true);
          if (action is not null) ApplySavedRuleAction(promptId, action);
        },
        cancellationToken);
  }

  // The write is committed even when the refresh after it fails, so the cached rule takes it now.
  private void ApplySavedRuleAction(string promptId, string action)
  {
    AgentPrompts = AgentPrompts.Select(rule => rule.Id == promptId ? rule with { AutomodAction = action } : rule).ToArray();
    ApplyAgentPromptRows();
    OnPropertyChanged(nameof(AgentPrompts));
  }
}
