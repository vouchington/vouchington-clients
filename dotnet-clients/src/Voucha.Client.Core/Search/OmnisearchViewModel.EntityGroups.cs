using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Navigation;
using Voucha.Client.Core.Support;

namespace Voucha.Client.Core.Search;

public sealed partial class OmnisearchViewModel
{
  private static OmnisearchResultGroup? PeopleGroup(CombinedSearchResponse response, IUiLocalization localization)
  {
    if (response.People is not { Count: > 0 } people) return null;
    var label = L(localization, UiMessageKey.SharedCommandSearchGroupsPeople);
    return new(label, people.Select(person => new OmnisearchResultRow(
        label, person.Username, string.Empty, NativePath: NativeRoutePath.Entity("user", person.Username))).ToArray());
  }

  private static OmnisearchResultGroup? SourcesGroup(CombinedSearchResponse response, IUiLocalization localization)
  {
    if (response.Sources is not { Count: > 0 } sources) return null;
    var label = L(localization, UiMessageKey.SharedCommandSearchGroupsSources);
    return new(label, sources.Select(source => new OmnisearchResultRow(
        label, TrimmedText.NonEmpty(source.Title) ?? source.Topic.Name,
        (source.HomePageUrl ?? source.RssFeedUrl).Url.Host,
        NativePath: NativeRoutePath.Entity("source", source.Topic.Slug))).ToArray());
  }

  private static OmnisearchResultGroup? ListsGroup(CombinedSearchResponse response, IUiLocalization localization)
  {
    if (response.Lists is not { Count: > 0 } lists) return null;
    var label = L(localization, UiMessageKey.SharedCommandSearchGroupsLists);
    return new(label, lists.Select(list => new OmnisearchResultRow(
        label, list.Name, string.Empty, NativePath: NativeRoutePath.Entity("list", list.Id))).ToArray());
  }
}
