namespace Voucha.Client.Core.Households;

public sealed partial class HouseholdViewModel
{
  private HouseholdNotificationPlan ApplyDisplayedHouseholdsLocked()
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
      // A reload during a change replaces the sections, and the new controls must stay disabled too.
      if (!isOwned && pendingFinancialAccessOwnerIds.Contains(household.OwnerId)) added.SetChangingFinancialAccess(true);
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
