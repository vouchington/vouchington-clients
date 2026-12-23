namespace Voucha.Client.Core.Communities;

/// <summary>
/// The text the person typed over the rule being edited. What a list load shows is never an edit.
/// </summary>
public sealed class CommunityRuleTextEdit
{
  private string? ruleId;
  private string? loaded;
  private string? unsaved;
  // Text saves still running, counted per rule. Only a save's own end lowers its count.
  private readonly Dictionary<string, int> saving = [];

  /// <summary>A save ended and finished the edit, so the field shows the rule's text again.</summary>
  public event EventHandler? Finished;

  /// <summary>An update was refused because the box was cleared, and it is still blank.</summary>
  public bool IsRequired { get; private set; }

  /// <summary><see cref="IsRequired"/> changed.</summary>
  public event EventHandler? RequiredChanged;

  /// <summary>What the field shows; null while the rule's text cannot be edited.</summary>
  public string? Shown => loaded is null ? null : unsaved ?? loaded;

  /// <summary>What an update sends; null leaves the rule's text alone.</summary>
  public string? Edited => loaded is null ? null : unsaved;

  /// <summary>Text controls on some platforms return other line endings than they were given.</summary>
  public static string Lines(string? text) =>
      (text ?? string.Empty).ReplaceLineEndings("\n");

  /// <summary>
  /// Call before an update. A box the person cleared cannot be saved: this marks the text as
  /// required and returns true, so that nothing is sent.
  /// </summary>
  public bool RefuseCleared()
  {
    if (!IsCleared) return false;
    Require(true);
    return true;
  }

  /// <summary>
  /// Call when a write of this rule's text starts, and the returned action when it ends. An edit the
  /// person has not touched since is finished once the write succeeds. While it runs, a list load
  /// drops no edit of that rule.
  /// </summary>
  public Action<bool> Writing()
  {
    if (ruleId is not { } rule || Edited is not { } typed) return static _ => { };
    saving[rule] = saving.GetValueOrDefault(rule) + 1;
    return saved =>
    {
      if (--saving[rule] == 0) saving.Remove(rule);
      if (!saved || rule != ruleId || !Same(unsaved, typed)) return;
      unsaved = null;
      Finished?.Invoke(this, EventArgs.Empty);
    };
  }

  public void Load(string? id, string? text)
  {
    var next = text is null ? null : Lines(text);
    if (id != ruleId || next is null)
    {
      unsaved = null;
    }
    else if (next != loaded && !saving.ContainsKey(id ?? string.Empty))
    {
      // An edit that was undone is dropped, so the old text is never sent over the new one.
      if (Same(unsaved, loaded) || Same(unsaved, next)) unsaved = null;
    }
    ruleId = id;
    loaded = next;
    if (!IsCleared) Require(false);
  }

  public void Type(string? text)
  {
    var next = Lines(text);
    if (loaded is not null && next != Shown) unsaved = next;
    if (!IsCleared) Require(false);
  }

  private bool IsCleared => Edited is { } text && string.IsNullOrWhiteSpace(text);

  private void Require(bool required)
  {
    if (IsRequired == required) return;
    IsRequired = required;
    RequiredChanged?.Invoke(this, EventArgs.Empty);
  }

  private static bool Same(string? first, string? second) =>
      first is not null && second is not null && first.Trim() == second.Trim();
}
