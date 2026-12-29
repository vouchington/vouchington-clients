using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Engineering;

public sealed record FirstSplitRow(string Family, string Tables, string? Status, bool CanStart);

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
    if (!row.CanStart || !FirstSplits.Contains(row)) return Task.CompletedTask;
    return ConfirmPartitionJobAsync(new("createPartitions", FirstSplit: row.Family), confirm, cancellationToken);
  }

  private FirstSplitRow? FirstSplit(IGrouping<string, PartitionTable> family)
  {
    var tables = localization.Resolve(UiText.Verbatim(string.Join(", ", family.Select(t => t.Name))));
    var status = SplitStatus(family);
    if (status is null && !family.All(t => t is { PartitionCount: 1, Partitions: [{ Bound: "DEFAULT" }] }))
      return null;
    return new(family.Key, tables, status, !IsLoading && status is null);
  }

  private string? SplitStatus(IGrouping<string, PartitionTable> family)
  {
    if (family.Any(t => t.SplitRefusal == "validate_timeout"))
      return localization.Localize(UiMessageKey.AdminPostgresqlSplitValidationTimeout);
    if (queuedSplits.Contains(family.Key) || family.Any(t => t.FirstSplitPending == true))
      return localization.Localize(UiMessageKey.NativeDotnetEngineeringPostgresqlPending);
    if (family.Any(t => t.SplitRefusal is not null || t.EstimatedRows is null || t.MinimumSplitRows is null))
      return localization.Localize(UiMessageKey.NativeDotnetGrowthUnavailable);
    var blocker = family.FirstOrDefault(t => t.EstimatedRows < t.MinimumSplitRows);
    return blocker is null ? null : localization.Format(UiMessageKey.AdminPostgresqlBelowMinimum,
        ("table", blocker.Name), ("minimum", localization.FormatNumber(blocker.MinimumSplitRows!.Value)));
  }
}
