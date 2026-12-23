#pragma warning disable CA1031
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Settings;

public sealed partial class SettingsViewModel
{
  /// <summary>
  /// Asks the member to confirm, then deletes the account they typed the phrase for, and asks again when
  /// the server refuses the proof. Returns true when the app must sign out.
  /// </summary>
  public async Task<bool> DeleteAccountAsync(CancellationToken cancellationToken = default)
  {
    if (accountDeletionInFlight) return false;
    if (!HasTypedDeletionPhrase)
    {
      ErrorMessage = localization.Format(
          UiMessageKey.NativeDotnetCsharpTypeDeleteConfirmation,
          ("phrase", DeleteAccountConfirmationPhrase));
      return false;
    }

    // The page must know which account and session the phrase was typed in.
    if (currentUserIdOrSlug is not { } ownerId || sessionStore is null) return false;
    var ownerInvalidationGeneration = Volatile.Read(ref apiKeyOwnerInvalidationGeneration);
    var (signedInId, epoch) = sessionStore.Current.MemberBinding;
    bool IsSameAccount() => IsCurrentApiKeyOwner(ownerId, ownerInvalidationGeneration) &&
        sessionStore.Current.MemberBinding == (ownerId, epoch);
    if (signedInId != ownerId) return false;

    var mayHaveBeenSent = false;
    long? BindSession()
    {
      // A confirmation can outlast the account: check again, as late as possible before sending.
      if (!IsSameAccount()) throw new AccountChangeNotSentException();
      mayHaveBeenSent = true;
      return epoch;
    }

    SetAccountDeletionInFlight(true);
    try
    {
      while (IsSameAccount())
      {
        mayHaveBeenSent = false;
        try
        {
          var response = await settingsService.DeleteUserAsync(ownerId, BindSession, cancellationToken)
              .ConfigureAwait(true);
          return CompleteAccountDeletion(response, ownerId, ownerInvalidationGeneration);
        }
        catch (VouchaApiException ex) when (ex.IsMfaReauthRequired)
        {
          // The proof was refused. The next attempt asks for a new one.
        }
      }
      return false;
    }
    // Only a cancelled confirmation or an account change before sending ends without an error. Any other
    // cancellation may follow the server deleting the account.
    catch (AccountChangeNotSentException)
    {
      return false;
    }
    catch (Exception ex)
    {
      // The account may already be deleted, so a lost session does not hide the failure.
      if (ownerInvalidationGeneration == Volatile.Read(ref apiKeyOwnerInvalidationGeneration) ||
          (mayHaveBeenSent && currentUserIdOrSlug is null)) ErrorMessage = ex.Message;
      return false;
    }
    finally
    {
      SetAccountDeletionInFlight(false);
    }
  }

  private bool CompleteAccountDeletion(DeleteUserResponse response, string ownerId, int ownerInvalidationGeneration)
  {
    // Closing the confirmation reloads the page, and that reload can find the deleted session already
    // gone. Only another account signing in makes this response stale.
    if (Volatile.Read(ref settingsViewModelDisposed) != 0 ||
        (currentUserIdOrSlug is not null && !IsCurrentApiKeyOwner(ownerId, ownerInvalidationGeneration))) return false;
    if (!response.Logout) return false;
    InvalidateApiKeyOwnerIdentity();
    IdentitySummary = localization.Localize(UiMessageKey.NativeDotnetCsharpAccountDeleted);
    return true;
  }

  private void SetAccountDeletionInFlight(bool inFlight)
  {
    accountDeletionInFlight = inFlight;
    OnPropertyChanged(nameof(CanDeleteAccount));
  }
}
#pragma warning restore CA1031
