namespace Voucha.Client.Core.Communities;

/// <summary>
/// The text the person typed over the rule being edited. What a list load shows is never an edit.
/// </summary>
public sealed class CommunityRuleTextEdit
{
  private string? ruleId;
  private string? loaded;
  private string? unsaved;
  private string? sent;
  private long writes;

  /// <summary>What the field shows; null while the rule's text cannot be edited.</summary>
  public string? Shown => loaded is null ? null : unsaved ?? loaded;

  /// <summary>What an update sends; null leaves the rule's text alone.</summary>
  public string? Edited => loaded is null ? null : unsaved;

  /// <summary>Text controls on some platforms return other line endings than they were given.</summary>
  public static string Lines(string? text) =>
      (text ?? string.Empty).ReplaceLineEndings("\n");

  /// <summary>
  /// While a write of the edit runs, loading its text back is not another person's change.
  /// The returned action ends that for this write only, never for a newer one.
  /// </summary>
  public Action Writing()
  {
    if (Edited is null) return static () => { };
    var write = ++writes;
    sent = Edited;
    return () =>
    {
      if (write == writes) sent = null;
    };
  }

  public void Load(string? id, string? text)
  {
    var next = text is null ? null : Lines(text);
    if (id != ruleId || next is null)
    {
      unsaved = sent = null;
    }
    else if (next != loaded)
    {
      // An edit that was undone is dropped, so the old text is never sent over the new one.
      var undone = Same(unsaved, loaded) && !Same(sent, next);
      if (undone || Same(unsaved, next)) unsaved = null;
    }
    ruleId = id;
    loaded = next;
  }

  public void Type(string? text)
  {
    var next = Lines(text);
    if (loaded is not null && next != Shown) unsaved = next;
  }

  private static bool Same(string? first, string? second) =>
      first is not null && second is not null && first.Trim() == second.Trim();
}
