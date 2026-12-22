using Voucha.Client.Core.Api;

namespace Voucha.Client.Core.Engineering;

public sealed partial class DynamicConfigViewModel
{
  private bool TryGetMutationTarget(DynamicConfigFieldViewModel field, out MutationTarget target)
  {
    if (CanMutate && Fields.Contains(field) && SelectedNamespace is { } selected)
    {
      target = new MutationTarget(selected.Namespace, selectionVersion);
      return true;
    }
    target = default;
    return false;
  }

  private bool IsCurrent(MutationTarget target) =>
      selectionVersion == target.SelectionVersion && SelectedNamespace?.Namespace == target.Namespace;

  private void ApplyNamespace(DynamicConfigNamespace value)
  {
    var refreshed = SelectedNamespace?.Namespace == value.Namespace ? Fields : [];
    SelectedNamespace = value;
    Fields = value.Fields.Select(field =>
    {
      var next = new DynamicConfigFieldViewModel(field, localization);
      if (refreshed.FirstOrDefault(previous => previous.Name == field.Name) is { } previous)
        next.CarryConflict(previous);
      return next;
    }).ToArray();
  }

  private void ApplyNamespaceAfterSave(DynamicConfigNamespace value, DynamicConfigFieldViewModel savedField)
  {
    var currentFields = new Dictionary<string, Queue<DynamicConfigFieldViewModel>>(StringComparer.Ordinal);
    foreach (var field in Fields)
    {
      if (!currentFields.TryGetValue(field.Name, out var matches))
      {
        matches = new Queue<DynamicConfigFieldViewModel>();
        currentFields.Add(field.Name, matches);
      }
      matches.Enqueue(field);
    }
    SelectedNamespace = value;
    Fields = value.Fields.Select(field =>
    {
      if (!currentFields.TryGetValue(field.Name, out var matches) || matches.Count == 0)
      {
        return new DynamicConfigFieldViewModel(
            field,
            localization);
      }
      var current = matches.Dequeue();
      if (ReferenceEquals(current, savedField)) current.Apply(field);
      else current.ApplyPreservingDraft(field);
      return current;
    }).ToArray();
  }

  // Pass savedField when only that field is known to be current.
  private Task ApplyRemoteFeatureFlagsAsync(DynamicConfigNamespace value, string? savedField)
  {
    var flags = value.Config
        .Where(pair => pair.Value is DynamicConfigBooleanValue)
        .ToDictionary(pair => pair.Key, pair => ((DynamicConfigBooleanValue)pair.Value).Value, StringComparer.Ordinal);
    return savedField is null
        ? featureFlags.ApplyAuthoritativeRemoteAsync(flags)
        : featureFlags.ApplySavedFlagAsync(savedField, flags);
  }

  private void ApplySearch()
  {
    FilteredNamespaces = namespaces.Where(item =>
        item.Label.Contains(SearchText, StringComparison.OrdinalIgnoreCase) ||
        item.Namespace.Contains(SearchText, StringComparison.OrdinalIgnoreCase) ||
        item.Description.Contains(SearchText, StringComparison.OrdinalIgnoreCase)).ToArray();
    OnPropertyChanged(nameof(FilteredNamespaceOptions));
  }

  private void NotifySelection()
  {
    OnPropertyChanged(nameof(CanMutate));
    OnPropertyChanged(nameof(IsReadOnly));
  }

  private static bool IsExpected(Exception ex) =>
      ex is VouchaApiException or HttpRequestException or InvalidOperationException or System.Text.Json.JsonException or IOException;

  private readonly record struct MutationTarget(string Namespace, int SelectionVersion);
}
