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
    catch (VouchaApiException ex) when (DynamicConfigSaveFailures.IsSavedNotApplied(ex))
    {
      await ReloadSavedAsync(WithValue(loaded, field.Name, value), field, value, target, cancellationToken).ConfigureAwait(true);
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

  // The value is stored but not in effect yet. Reading the namespace makes the server try again, so the
  // save is not sent twice. Only the values that read returns are published to the rest of the app.
  private async Task ReloadSavedAsync(
      DynamicConfigNamespace saved,
      DynamicConfigFieldViewModel field,
      DynamicConfigValue value,
      MutationTarget target,
      CancellationToken cancellationToken)
  {
    if (IsCurrent(target))
    {
      field.ClearConflict();
      ApplyNamespaceAfterSave(saved, field);
      SetLocalizedError(UiText.Localized(UiMessageKey.ExtractedDynamicConfigFieldRowNotApplied));
    }
    bool inEffect;
    try
    {
      var fresh = (await service.FetchNamespaceAsync(target.Namespace, cancellationToken).ConfigureAwait(true)).Namespace;
      await ApplyFeatureFlagsAsync(fresh).ConfigureAwait(true);
      if (!IsCurrent(target)) return;
      ApplyNamespaceAfterSave(fresh, field);
      inEffect = fresh.Config.TryGetValue(field.Name, out var live) && live == value;
    }
    catch (Exception ex) when (IsExpected(ex))
    {
      return;
    }
    if (inEffect)
    {
      ErrorMessage = null;
      SetLocalizedFeedback(UiText.Localized(UiMessageKey.NativeSwiftDynamicConfigFeatureFlagsUpdated));
    }
    // While the value is not in effect, that is the thing to report, not a failed history reload.
    await ReloadHistoryAsync(target, cancellationToken, reportsFailure: inEffect).ConfigureAwait(true);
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

  private Task ApplyFeatureFlagsAsync(DynamicConfigNamespace value) =>
      value.Namespace == FeatureFlagsNamespace ? ApplyRemoteFeatureFlagsAsync(value) : Task.CompletedTask;

  private static DynamicConfigNamespace WithValue(DynamicConfigNamespace source, string name, DynamicConfigValue value) =>
      source with
      {
        Config = new Dictionary<string, DynamicConfigValue>(source.Config, StringComparer.Ordinal) { [name] = value },
        Fields = source.Fields.Select(field => field.Name == name ? field with { Value = value } : field).ToArray(),
      };
}
