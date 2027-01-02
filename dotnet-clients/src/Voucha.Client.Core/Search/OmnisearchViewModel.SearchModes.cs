using Voucha.Client.Core.Analytics;
using Voucha.Client.Core.Api;

namespace Voucha.Client.Core.Search;

public sealed partial class OmnisearchViewModel
{
  public CommandTab? SelectedTab { get; private set; } = CommandTab.All;

  private void SelectGroup(CombinedSearchGroup? group) => SelectedTab = group switch
  {
    CombinedSearchGroup.People => CommandTab.People,
    CombinedSearchGroup.Sources => CommandTab.Sources,
    CombinedSearchGroup.Lists => CommandTab.Lists,
    null => CommandTab.All,
    _ => throw new ArgumentOutOfRangeException(nameof(group)),
  };

  public bool CanSearchPeople => SupportsWebSearchNavigation && ViewerIsAuthenticated &&
      (sessionStore is null || sessionStore.Current.IsAuthenticated);

  public Task SearchAsync(CancellationToken cancellationToken = default) =>
      RunSearchAsync(null, cancellationToken);

  public Task SearchGroupAsync(CombinedSearchGroup group, CancellationToken cancellationToken = default) =>
      !SupportsWebSearchNavigation || (group == CombinedSearchGroup.People && !CanSearchPeople)
          ? Task.CompletedTask
          : RunSearchAsync(group, cancellationToken);

  private async Task<Func<IReadOnlyList<OmnisearchResultGroup>>> SearchCombinedAsync(
      string trimmed,
      CombinedSearchGroup? group,
      CancellationToken cancellationToken)
  {
    var response = await client.CombinedSearchAsync(trimmed, 10, group, cancellationToken).ConfigureAwait(true);
    if (!CanSearchPeople) response = response with { People = null };
    return () => MapGroups(response, localization);
  }

  private async Task<Func<IReadOnlyList<OmnisearchResultGroup>>> SearchFediverseAsync(
      string trimmed,
      CancellationToken cancellationToken)
  {
    var response = await client.FediverseSearchAsync(
        query: trimmed,
        providers: fediverseProviders,
        limit: 10,
        cancellationToken: cancellationToken).ConfigureAwait(true);
    return () => MapFediverseGroups(response, localization);
  }

  private static string? FediverseProviderFilter(string? provider) =>
      provider is "peertube" or "mastodon" or "lemmy" or "bluesky" ? provider : null;
}
