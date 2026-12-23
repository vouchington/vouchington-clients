using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Engineering;

public sealed partial class DynamicConfigViewModel
{
  private async Task<bool> SaveAsync(
      DynamicConfigFieldViewModel field,
      DynamicConfigValue value,
      DynamicConfigValue expected,
      MutationTarget target,
      CancellationToken cancellationToken)
  {
    var loaded = SelectedNamespace!;
    IsSaving = true;
    ErrorMessage = null;
    SetLocalizedFeedback(null);
    try
    {
      var response = await service.UpdateFieldAsync(target.Namespace, field.Name, value, expected, cancellationToken).ConfigureAwait(true);
      await ApplyFeatureFlagsAsync(response.Namespace).ConfigureAwait(true);
      if (!IsCurrent(target)) return true;
      field.ClearConflict();
      ApplyNamespaceAfterSave(response.Namespace, field);
      SetLocalizedFeedback(UiText.Localized(response.Changed
          ? UiMessageKey.NativeSwiftDynamicConfigFeatureFlagsUpdated
          : UiMessageKey.NativeSwiftDynamicConfigFeatureFlagsNoChange));
      if (response.Changed) await ReloadHistoryAsync(target, cancellationToken).ConfigureAwait(true);
      return true;
    }
    catch (VouchaApiException ex) when (DynamicConfigSaveFailures.IsSavedWithoutHistory(ex))
    {
      await ReloadAppliedAsync(WithValue(loaded, field.Name, value), field, target, cancellationToken).ConfigureAwait(true);
      return true;
    }
    catch (Exception ex) when (IsExpected(ex))
    {
      if (IsCurrent(target))
      {
        if (DynamicConfigSaveFailures.ConflictValues(ex, field.Name) is { } stored)
        {
          field.SetConflict(value, stored.Current, stored.Related);
          SetLocalizedError(UiText.Localized(
              UiMessageKey.ExtractedDynamicConfigFieldRowConflict,
              ("value", field.StoredValuesText)));
        }
        else
        {
          SetLocalizedError(UiText.Localized(
              UiMessageKey.NativeSwiftDynamicConfigFeatureFlagsUpdateFailedReason,
              ("error", UiText.ExternalContent(ex.Message))));
        }
      }
      return false;
    }
    finally { IsSaving = false; }
  }

  // The write was applied: show it, then read the stored values back without sending it again.
  private async Task ReloadAppliedAsync(
      DynamicConfigNamespace applied,
      DynamicConfigFieldViewModel field,
      MutationTarget target,
      CancellationToken cancellationToken)
  {
    await ApplyFeatureFlagsAsync(applied, field.Name).ConfigureAwait(true);
    if (IsCurrent(target))
    {
      field.ClearConflict();
      ApplyNamespaceAfterSave(applied, field);
      SetLocalizedError(UiText.Localized(UiMessageKey.ExtractedDynamicConfigFieldRowHistoryMissing));
    }
    try
    {
      var fresh = (await service.FetchNamespaceAsync(target.Namespace, cancellationToken).ConfigureAwait(true)).Namespace;
      await ApplyFeatureFlagsAsync(fresh).ConfigureAwait(true);
      if (!IsCurrent(target)) return;
      ApplyNamespaceAfterSave(fresh, field);
    }
    catch (Exception ex) when (IsExpected(ex))
    {
      return;
    }
    // The missing entry is the thing to report, so a failed history reload does not replace it.
    await ReloadHistoryAsync(target, cancellationToken, reportsFailure: false).ConfigureAwait(true);
  }

  private async Task ReloadHistoryAsync(
      MutationTarget target, CancellationToken cancellationToken, bool reportsFailure = true)
  {
    try
    {
      var refreshed = await service.FetchHistoryAsync(target.Namespace, cancellationToken).ConfigureAwait(true);
      if (IsCurrent(target)) History = refreshed.History;
    }
    catch (Exception ex) when (IsExpected(ex))
    {
      if (reportsFailure && IsCurrent(target)) SetHistoryWarning(ex.Message);
    }
  }

  private void SetHistoryWarning(string reason) =>
      SetLocalizedError(UiText.Localized(
          UiMessageKey.NativeSwiftDynamicConfigFeatureFlagsUpdatedHistoryFailedReason,
          ("error", UiText.ExternalContent(reason))));

  private Task ApplyFeatureFlagsAsync(DynamicConfigNamespace value, string? savedField = null) =>
      value.Namespace == FeatureFlagsNamespace ? ApplyRemoteFeatureFlagsAsync(value, savedField) : Task.CompletedTask;

  private static DynamicConfigNamespace WithValue(DynamicConfigNamespace source, string name, DynamicConfigValue value) =>
      source with
      {
        Config = new Dictionary<string, DynamicConfigValue>(source.Config, StringComparer.Ordinal) { [name] = value },
        Fields = source.Fields.Select(field => field.Name == name ? field with { Value = value } : field).ToArray(),
      };
}
