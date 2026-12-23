using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Households;

public sealed partial class HouseholdSection
{
  private bool isChangingFinancialAccess;
  private UiMessageKey? financialAccessMessage;

  public string LocalizedFinancialAccessSuccess => HasFinancialAccessSuccess
      ? localization.Localize(financialAccessMessage!.Value)
      : string.Empty;

  public bool HasFinancialAccessSuccess => financialAccessMessage is not null && !HasFinancialAccessFailure;

  public string LocalizedFinancialAccessFailure => HasFinancialAccessFailure
      ? localization.Localize(UiMessageKey.SettingsHouseholdFinancialAccessUpdateFailed)
      : string.Empty;

  public bool HasFinancialAccessFailure =>
      financialAccessMessage == UiMessageKey.SettingsHouseholdFinancialAccessUpdateFailed;

  /// <summary>The server's reason, when it refused the change.</summary>
  public string? ExternalContentFinancialAccessError { get; private set; }

  public bool HasFinancialAccessError => !string.IsNullOrWhiteSpace(ExternalContentFinancialAccessError);

  internal bool HasLoadedMembers => pagination.HasLoadedPage && Members.Count > 0;

  internal void SetFinancialAccessNotice(UiMessageKey? message, string? serverError = null)
  {
    financialAccessMessage = message;
    ExternalContentFinancialAccessError = serverError;
    PublishFinancialAccessNotice();
  }

  internal void SetChangingFinancialAccess(bool changing)
  {
    isChangingFinancialAccess = changing;
    Members = Members.Select(row => row with { IsChangingFinancialAccess = changing }).ToArray();
  }

  /// <summary>Shows a confirmed change and drops any page requested before it, which could be stale.</summary>
  internal void ApplyFinancialAccess(bool granted)
  {
    CancelLoad();
    pagination.ReplaceItems(Members.Select(row => row.Membership.FinancialAccessGranted is null
        ? row.Membership
        : row.Membership with { FinancialAccessGranted = granted }));
    Members = pagination.Items.Select(ToRow).ToArray();
  }

  /// <summary>Drops rows whose state is no longer known, so that they are read again.</summary>
  internal void ForgetMembers()
  {
    ResetForReload();
    Members = [];
  }

  private HouseholdMemberRow ToRow(HouseholdMembership membership) =>
      HouseholdMemberRow.FromMembership(membership, IsOwned, localization) with
      {
        IsChangingFinancialAccess = isChangingFinancialAccess,
      };

  private void PublishFinancialAccessNotice()
  {
    OnPropertyChanged(nameof(LocalizedFinancialAccessSuccess));
    OnPropertyChanged(nameof(HasFinancialAccessSuccess));
    OnPropertyChanged(nameof(LocalizedFinancialAccessFailure));
    OnPropertyChanged(nameof(HasFinancialAccessFailure));
    OnPropertyChanged(nameof(ExternalContentFinancialAccessError));
    OnPropertyChanged(nameof(HasFinancialAccessError));
  }
}
