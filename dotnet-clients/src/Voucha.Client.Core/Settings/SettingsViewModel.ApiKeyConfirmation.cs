using Voucha.Client.Core.Api;

namespace Voucha.Client.Core.Settings;

public sealed partial class SettingsViewModel
{
  private (string OwnerId, string Type, IReadOnlyList<string> Scopes)? retainedApiKeyScopeChoice;
  private int apiKeyListVersion;

  /// <summary>
  /// Sends a key-issuing request, which asks the member to confirm, and asks again when the server
  /// refuses the proof. Returns null when nothing was issued: the member cancelled, or the account changed.
  /// </summary>
  private async Task<ApiKeyCreationResponse?> IssueApiKeyAsync(
      Func<Task<ApiKeyCreationResponse>> send, string ownerId, int ownerInvalidationGeneration, long operation)
  {
    while (IsCurrentApiKeyOwner(ownerId, ownerInvalidationGeneration) && IsCurrentApiKeySecretOperation(operation))
    {
      try
      {
        return await send().ConfigureAwait(true);
      }
      catch (VouchaApiException ex) when (ex.IsMfaReauthRequired)
      {
        // The proof was refused. The next attempt asks for a new one.
      }
      // HttpClient reports a network timeout as a cancellation too; that one stays an error.
      catch (OperationCanceledException ex) when (ex.InnerException is not TimeoutException)
      {
        return null;
      }
    }
    return null;
  }

  private void RetainApiKeyScopeChoice()
  {
    if (currentUserIdOrSlug is { } ownerId && SelectedApiKeyScopes is { Count: > 0 } selected)
      retainedApiKeyScopeChoice = (ownerId, ApiKeyType, selected);
  }

  private void RestoreApiKeyScopeChoice()
  {
    if (retainedApiKeyScopeChoice is not { } choice) return;
    retainedApiKeyScopeChoice = null;
    if (choice.OwnerId != currentUserIdOrSlug || choice.Type != ApiKeyType) return;
    foreach (var scope in choice.Scopes.Where(scope => scopeSelection.Scopes.Any(entry => entry.Scope == scope)))
      SetApiKeyScopeSelected(scope, true);
  }

  /// <summary>After a key is created, the next one starts from the defaults.</summary>
  private void ClearApiKeyChoices()
  {
    apiKeyLifetimeDefaultedFor = null;
    retainedApiKeyScopeChoice = null;
    RebuildScopeSelection();
  }
}
