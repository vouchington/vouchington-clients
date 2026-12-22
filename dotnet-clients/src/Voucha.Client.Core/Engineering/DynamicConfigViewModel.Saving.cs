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
      await ReloadAppliedAsync(WithValue(loaded, field.Name, value), field, target, ex, cancellationToken).ConfigureAwait(true);
      return true;
    }
    catch (Exception ex) when (IsExpected(ex))
    {
      if (IsCurrent(target))
      {
        var reason = ex.Message;
        if (DynamicConfigSaveFailures.ConflictValue(ex, field.Name) is { } current)
        {
          field.SetConflict(value, current);
          reason = ((VouchaApiException)ex).ApiMessage ?? reason;
        }
        SetLocalizedError(UiText.Localized(
            UiMessageKey.NativeSwiftDynamicConfigFeatureFlagsUpdateFailedReason,
            ("error", UiText.ExternalContent(reason))));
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
      VouchaApiException failure,
      CancellationToken cancellationToken)
  {
    await ApplyFeatureFlagsAsync(applied, field.Name).ConfigureAwait(true);
    if (IsCurrent(target))
    {
      field.ClearConflict();
      ApplyNamespaceAfterSave(applied, field);
      SetHistoryWarning(failure.ApiMessage ?? failure.Message);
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
    await ReloadHistoryAsync(target, cancellationToken).ConfigureAwait(true);
  }

  private async Task ReloadHistoryAsync(MutationTarget target, CancellationToken cancellationToken)
  {
    try
    {
      var refreshed = await service.FetchHistoryAsync(target.Namespace, cancellationToken).ConfigureAwait(true);
      if (IsCurrent(target)) History = refreshed.History;
    }
    catch (Exception ex) when (IsExpected(ex))
    {
      if (IsCurrent(target)) SetHistoryWarning(ex.Message);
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
