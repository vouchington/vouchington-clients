namespace Voucha.Client.Core.Communities;

/// <summary>
/// The action the person chose for the rule being edited. What a list load shows is never a choice.
/// </summary>
public sealed class CommunityRuleActionPick
{
  private string? ruleId;
  private string? loaded;
  private string? unsaved;

  /// <summary>What the picker shows; null while the rule is not loaded.</summary>
  public string? Shown => loaded is null ? null : unsaved ?? loaded;

  /// <summary>What an update sends; null leaves the rule's action alone.</summary>
  public string? Picked => loaded is null ? null : unsaved;

  public void Load(string? id, string? action)
  {
    if (id != ruleId) unsaved = null;
    ruleId = id;
    loaded = action;
  }

  public void Pick(string? action) =>
      unsaved = action != loaded && CommunityRuleActions.IsSelectable(action) ? action : null;

  public void Saved(string? id, string? sent)
  {
    if (id == ruleId && unsaved == sent) unsaved = null;
  }
}
