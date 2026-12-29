using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Engineering;

public sealed record FirstSplitRow(
    string FamilyId,
    IReadOnlyList<string> TableNames,
    UiText? StatusText,
    bool CanStart,
    IUiLocalization Localization)
{
  public UiText FamilyText => UiText.ProtocolValue(FamilyId);
  public UiText TablesText => UiText.Joined(", ", TableNames.Select(UiText.ProtocolValue).ToArray());
  public string Family => Localization.Resolve(FamilyText);
  public string Tables => Localization.Resolve(TablesText);
  public string? Status => StatusText is { } text ? Localization.Resolve(text) : null;
}

public sealed partial class EngineeringPostgreSqlViewModel
{
  private readonly HashSet<string> queuedSplits = new(StringComparer.Ordinal);

  public IReadOnlyList<FirstSplitRow> FirstSplits => !IsRangeAuthorized || Partitions is null ? [] :
      Partitions.Tables.Where(t => t.SplitOperator is "classifier" or "user-data-request")
          .GroupBy(t => t.SplitOperator!, StringComparer.Ordinal)
          .Select(FirstSplit)
          .OfType<FirstSplitRow>()
          .ToArray();

  public Task ConfirmFirstSplitAsync(
      FirstSplitRow row,
      Func<PsqlJobBody, Task<bool>> confirm,
      CancellationToken cancellationToken = default)
  {
    ArgumentNullException.ThrowIfNull(row);
    ArgumentNullException.ThrowIfNull(confirm);
    if (!row.CanStart || !FirstSplits.Any(current => current.CanStart && current.FamilyId == row.FamilyId &&
        current.TableNames.SequenceEqual(row.TableNames, StringComparer.Ordinal))) return Task.CompletedTask;
    return ConfirmPartitionJobAsync(new("createPartitions", FirstSplit: row.FamilyId), confirm, cancellationToken);
  }

  private static bool IsDefaultOnly(PartitionTable table) =>
      table is { PartitionCount: 1, Partitions: [{ Bound: "DEFAULT" }] };

  private static bool HasWorkerStatus(PartitionTable table) =>
      table.FirstSplitPending == true || table.SplitRefusal is not null;

  private void ReconcileFirstSplits(PartitionStatusResponse snapshot)
  {
    foreach (var table in snapshot.Tables)
    {
      if (table.SplitOperator is { } family && (HasWorkerStatus(table) || !IsDefaultOnly(table)))
        queuedSplits.Remove(family);
    }
  }

  public void EndPartitionVisit()
  {
    CancelRangeOperation();
    if (queuedSplits.Count == 0) return;
    queuedSplits.Clear();
    Partitions = null;
    OnPropertyChanged(nameof(FirstSplits));
  }

  private FirstSplitRow? FirstSplit(IGrouping<string, PartitionTable> family)
  {
    if (!family.All(IsDefaultOnly) && !family.Any(HasWorkerStatus)) return null;
    var tables = family.Select(t => t.Name).ToArray();
    var status = SplitStatus(family);
    return new(family.Key, tables, status, !IsLoading && status is null, localization);
  }

  private UiText? SplitStatus(IGrouping<string, PartitionTable> family)
  {
    if (family.Any(t => t.SplitRefusal == "validate_timeout"))
      return UiText.Localized(UiMessageKey.AdminPostgresqlSplitValidationTimeout);
    if (queuedSplits.Contains(family.Key) || family.Any(t => t.FirstSplitPending == true))
      return UiText.Localized(UiMessageKey.NativeDotnetEngineeringPostgresqlPending);
    if (family.Any(t => t.SplitRefusal is not null || t.EstimatedRows is null || t.MinimumSplitRows is null))
      return UiText.Localized(UiMessageKey.NativeDotnetGrowthUnavailable);
    var blocker = family.FirstOrDefault(t => t.EstimatedRows < t.MinimumSplitRows);
    return blocker is null ? null : UiText.Localized(UiMessageKey.AdminPostgresqlBelowMinimum,
        ("table", UiText.ProtocolValue(blocker.Name)), ("minimum", UiText.Number(blocker.MinimumSplitRows!.Value)));
  }
}
