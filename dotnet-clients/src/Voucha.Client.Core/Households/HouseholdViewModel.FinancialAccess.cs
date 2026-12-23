using System.Net;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Households;

public sealed partial class HouseholdViewModel
{
  private readonly HashSet<string> pendingFinancialAccessOwnerIds = new(StringComparer.Ordinal);

  /// <summary>
  /// Changes the signed-in member's own consent. Consent is to the owner, so the answer applies to every
  /// household shared with that owner, and only while the account that asked is still signed in.
  /// </summary>
  public async Task SetFinancialAccessAsync(
      HouseholdSection section,
      HouseholdMemberRow member,
      bool granted,
      CancellationToken cancellationToken = default)
  {
    ArgumentNullException.ThrowIfNull(section);
    ArgumentNullException.ThrowIfNull(member);
    if (section.IsOwned || !Sections.Any(item => ReferenceEquals(item, section))) return;
    if (!section.Members.Any(item => item.Id == member.Id && item.ShowsFinancialAccess)) return;
    var account = CurrentBinding;
    if (!IsSignedInAs(account)) return;
    var ownerId = section.Household.OwnerId;
    if (!pendingFinancialAccessOwnerIds.Add(ownerId)) return;
    bool IsSameAccount() => IsSignedInAs(account);

    foreach (var shared in SharedSections(ownerId))
    {
      shared.SetChangingFinancialAccess(true);
      shared.SetFinancialAccessNotice(null);
    }
    try
    {
      // The epoch stops the write from being sent with another account's session.
      await service.SetFinancialAccessAsync(section.Id, granted, account?.Epoch, cancellationToken)
          .ConfigureAwait(true);
      if (!IsSameAccount()) return;
      await ApplyFinancialAccessAsync(ownerId, granted, account, cancellationToken).ConfigureAwait(true);
      if (!IsSameAccount()) return;
      section.SetFinancialAccessNotice(ChangedMessage(granted));
    }
    catch (VouchaApiException ex) when (IsRefusal(ex.StatusCode))
    {
      if (IsSameAccount())
        section.SetFinancialAccessNotice(UiMessageKey.SettingsHouseholdFinancialAccessUpdateFailed, ex.ApiMessage);
    }
    catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or OperationCanceledException
        or UnauthorizedAccessException)
    {
      if (!IsSameAccount()) return;
      // The server may have applied the change, so only a fresh read can be shown.
      await RereadFinancialAccessAsync(ownerId, account).ConfigureAwait(true);
      if (!IsSameAccount()) return;
      var confirmed = section.Members.FirstOrDefault(item => item.Id == member.Id);
      section.SetFinancialAccessNotice(confirmed?.Membership.FinancialAccessGranted == granted
          ? ChangedMessage(granted)
          : UiMessageKey.SettingsHouseholdFinancialAccessUpdateFailed);
    }
    finally
    {
      pendingFinancialAccessOwnerIds.Remove(ownerId);
      foreach (var shared in SharedSections(ownerId)) shared.SetChangingFinancialAccess(false);
    }
  }

  private async Task ApplyFinancialAccessAsync(
      string ownerId,
      bool granted,
      (string? AccountId, long Epoch)? account,
      CancellationToken cancellationToken)
  {
    var unread = new List<HouseholdSection>();
    foreach (var shared in SharedSections(ownerId))
    {
      if (shared.HasLoadedMembers) shared.ApplyFinancialAccess(granted);
      else unread.Add(shared);
    }
    await ReadMembersAgainAsync(unread, account, cancellationToken).ConfigureAwait(true);
  }

  // Not the caller's token: a cancelled change still has an unknown result to read.
  private Task RereadFinancialAccessAsync(string ownerId, (string? AccountId, long Epoch)? account) =>
      ReadMembersAgainAsync(SharedSections(ownerId), account, CancellationToken.None);

  private Task ReadMembersAgainAsync(
      IReadOnlyList<HouseholdSection> stale,
      (string? AccountId, long Epoch)? account,
      CancellationToken cancellationToken)
  {
    foreach (var section in stale) section.ForgetMembers();
    return Task.WhenAll(stale.Select(section => LoadMembershipsAsync(section.Id, account, cancellationToken)));
  }

  private HouseholdSection[] SharedSections(string ownerId) =>
      Sections.Where(section => section.IsReadOnly && section.Household.OwnerId == ownerId).ToArray();

  private static UiMessageKey ChangedMessage(bool granted) => granted
      ? UiMessageKey.SettingsHouseholdFinancialAccessAllowedToast
      : UiMessageKey.SettingsHouseholdFinancialAccessRemovedToast;

  /// <summary>The server answered that it did not make the change.</summary>
  private static bool IsRefusal(HttpStatusCode? status) =>
      status is >= HttpStatusCode.BadRequest and < HttpStatusCode.InternalServerError
          and not HttpStatusCode.RequestTimeout;
}
