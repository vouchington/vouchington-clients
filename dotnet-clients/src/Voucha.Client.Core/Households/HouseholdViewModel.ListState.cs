using Voucha.Client.Core.Api;

namespace Voucha.Client.Core.Households;

public sealed partial class HouseholdViewModel
{
  private HouseholdNotificationPlan ApplyDisplayedHouseholdsLocked(
      IReadOnlyDictionary<string, HouseholdMembershipsResponse>? previews = null)
  {
    var notifications = new HouseholdNotificationPlan { Sections = true };
    var households = ownedHousehold is null
        ? memberHouseholdPagination.Items
        : new[] { ownedHousehold! }.Concat(memberHouseholdPagination.Items);
    var previous = Sections.ToDictionary(section => section.Id, StringComparer.Ordinal);
    sections = households.Select(household =>
    {
      var isOwned = household.Id == ownedHousehold?.Id;
      if (previous.TryGetValue(household.Id, out var existing))
      {
        existing.RefreshSilently(household, isOwned);
        notifications.RefreshedSections.Add(existing);
        return existing;
      }
      var added = new HouseholdSection(household, isOwned, localization);
      var changingAccess = !isOwned && pendingFinancialAccessOwnerIds.Contains(household.OwnerId);
      if (!isOwned && !changingAccess && previews is not null && previews.TryGetValue(added.Id, out var preview)
          && preview.Results.All(member => member.HouseholdId == added.Id)
          && added.BeginNextPage() is { } request)
        added.ApplyMembers(request, preview.Results, preview.PageInfo, PendingRemovalIds(added.Id));
      // A reload during a change replaces the sections, and the new controls must stay disabled too.
      if (changingAccess) added.SetChangingFinancialAccess(true);
      return added;
    }).ToArray();
    return notifications;
  }

  private void NotifyMemberPaginationChanged()
  {
    OnPropertyChanged(nameof(HasMoreMemberHouseholds));
    OnPropertyChanged(nameof(IsLoadingMoreMemberHouseholds));
    OnPropertyChanged(nameof(HasMemberHouseholdError));
    OnPropertyChanged(nameof(ExternalContentMemberHouseholdError));
  }
}
