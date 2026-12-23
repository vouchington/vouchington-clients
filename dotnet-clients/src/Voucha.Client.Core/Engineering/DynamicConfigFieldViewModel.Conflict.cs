using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Engineering;

public sealed partial class DynamicConfigFieldViewModel
{
  private FieldConflict? conflict;

  public bool HasConflict => conflict is not null;

  /// <summary>The line naming the stored value beside a refused draft.</summary>
  public string? ConflictValueText => conflict is { } refused
      ? localization.Resolve(UiText.Localized(
          UiMessageKey.ExtractedDynamicConfigFieldRowStoredValue,
          ("value", Shown(refused.Current))))
      : null;

  internal DynamicConfigValue? RequestedValue => conflict?.Requested;

  /// <summary>
  /// The value a save compares against: the conflict's current value when one is shown,
  /// otherwise the value the draft started from.
  /// </summary>
  internal DynamicConfigValue Expected => conflict?.Current ?? (IsBoolean ? Field.Value : loadedValue);

  internal void SetConflict(DynamicConfigValue requested, DynamicConfigValue current)
  {
    // A refused draft stays until it is resolved, even when it matches the loaded value.
    if (!IsBoolean) isDraftDirty = true;
    Show(new FieldConflict(requested, current));
  }

  internal void ClearConflict() => Show(null);

  /// <summary>Keeps a refused draft across a refresh, against the value just loaded.</summary>
  internal void CarryConflict(DynamicConfigFieldViewModel previous)
  {
    if (previous.conflict is not { } refused) return;
    if (!IsBoolean) Draft = previous.Draft;
    SetConflict(refused.Requested, Field.Value);
  }

  private void Show(FieldConflict? next)
  {
    conflict = next;
    OnPropertyChanged(nameof(HasConflict));
    OnPropertyChanged(nameof(ConflictValueText));
    OnPropertyChanged(nameof(BooleanValue));
  }

  internal UiText Shown(DynamicConfigValue value) => value is DynamicConfigBooleanValue boolean
      ? UiText.Localized(boolean.Value
          ? UiMessageKey.NativeSwiftDynamicConfigFeatureFlagsEnabled
          : UiMessageKey.NativeSwiftDynamicConfigFeatureFlagsDisabled)
      : UiText.ExternalContent(Format(value, Culture));

  private sealed record FieldConflict(DynamicConfigValue Requested, DynamicConfigValue Current);
}
