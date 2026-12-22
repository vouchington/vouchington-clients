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
        () => service.UpdateAgentPromptAsync(
            communityIdOrSlug,
            promptId,
            new CommunityAgentPromptUpdateRequest(text, action),
            cancellationToken),
        cancellationToken);
  }
}
