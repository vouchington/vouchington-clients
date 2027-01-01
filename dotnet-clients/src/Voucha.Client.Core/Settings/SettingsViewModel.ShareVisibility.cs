using System.Diagnostics.CodeAnalysis;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Settings;

public sealed partial class SettingsViewModel
{
  private (string? AccountId, long Epoch)? shareOwner;
  private int shareRevision;
  private int shareLoadRevision;
  private bool savingShares;

  private (string? AccountId, long Epoch)? BeginShareVisibilityLoad()
  {
    var member = sessionStore?.Current.MemberBinding;
    if (member != shareOwner) savingShares = false;
    shareLoadRevision = shareRevision;
    shareOwner = member;
    return member;
  }

  private User ApplyShareVisibilityLoad(string id, User user)
  {
    if (shareOwner?.AccountId != id || user.Id != id || sessionStore?.Current.MemberBinding != shareOwner)
      return user with { SharesVisibility = null };
    // This GET started before a successful PATCH. Keep the committed audience.
    return shareLoadRevision != shareRevision
        ? user with { SharesVisibility = sessionStore?.Current.Identity?.SharesVisibility }
        : user;
  }

  private IEnumerable<SettingsSelectionRowViewModel> ShareVisibilityRows(User user)
  {
    if (sessionStore is not IShareVisibilitySession || shareOwner?.AccountId != user.Id ||
        shareOwner != sessionStore.Current.MemberBinding || user.SharesVisibility is not { } value ||
        !SettingsOptionSets.AudienceOptions.Any(option => option.Value == value)) yield break;
    yield return new("shares_visibility", T(UiMessageKey.SettingsPrivacySeeShares), SettingsOptionSets.AudienceOptions, value, localization)
    {
      IsEnabled = !savingShares,
    };
  }

  [SuppressMessage("Design", "CA1031:Do not catch general exception types",
      Justification = "A failed privacy change restores the picker and shows only the localized failure.")]
  private async Task UpdateSharesVisibilityAsync(SettingsSelectionRowViewModel row, CancellationToken cancellationToken)
  {
    if (sessionStore is not IShareVisibilitySession session || shareOwner is not { AccountId: { } id } owner ||
        sessionStore.Current.MemberBinding != owner || Volatile.Read(ref settingsViewModelDisposed) != 0 ||
        loadedUser?.Id != id || loadedUser.SharesVisibility == row.Value || savingShares ||
        !PrivacySelections.Contains(row) || !row.Options.Contains(row.SelectedOption)) return;
    var audience = row.Value;
    savingShares = true;
    row.IsEnabled = false;
    ErrorMessage = null;
    bool Current() => owner == shareOwner && owner == sessionStore.Current.MemberBinding &&
        Volatile.Read(ref settingsViewModelDisposed) == 0;
    try
    {
      var response = await settingsService.UpdateSharesVisibilityAsync(id, audience, owner.Epoch, cancellationToken)
          .ConfigureAwait(true);
      if (response.User?.Id != id || response.User.SharesVisibility != audience ||
          !session.ApplyShareVisibility(owner, audience)) throw new InvalidOperationException();
      if (!Current()) return;
      shareRevision++;
      if (loadedUser?.Id == id) loadedUser = loadedUser with { SharesVisibility = audience };
    }
    catch (Exception)
    {
      if (!Current()) return;
      ErrorMessage = localization.Localize(UiMessageKey.NativeDotnetCsharpActionFailed);
      errorMessageKey = UiMessageKey.NativeDotnetCsharpActionFailed;
    }
    finally
    {
      if (Current())
      {
        var visible = PrivacySelections.FirstOrDefault(option => option.Key == row.Key);
        if (visible is not null && loadedUser?.SharesVisibility is { } value)
        {
          visible.Value = value;
          visible.IsEnabled = true;
        }
        savingShares = false;
      }
    }
  }
}
