using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;

namespace Voucha.Client.Core.Settings;

public sealed partial class SettingsViewModel
{
  private (string OwnerId, string Type, IReadOnlyList<string> Scopes)? retainedApiKeyScopeChoice;
  private int apiKeyListVersion;

  /// <summary>
  /// Sends a key-issuing request, which asks the member to confirm. Returns null when nothing was
  /// issued: the member cancelled, or the account changed.
  /// </summary>
  private Task<ApiKeyCreationResponse?> IssueApiKeyAsync(
      Func<Task<ApiKeyCreationResponse>> send, string ownerId, int ownerInvalidationGeneration, long operation) =>
      ConfirmedAccountChange.SendAsync(settingsService.PinAccountSession(),
          () => IsCurrentApiKeyOwner(ownerId, ownerInvalidationGeneration) && IsCurrentApiKeySecretOperation(operation),
          send);

  /// <summary>Whether a failure leaves open that the server issued the key.</summary>
  private static bool IsApiKeyResultUnknown(Exception error) =>
      error is OperationCanceledException or (HttpRequestException and not VouchaApiException);

  /// <summary>The answer never arrived, so the server may have issued a key: read the list again.</summary>
  private async Task RefreshApiKeysAfterUnknownResultAsync(string ownerId, int ownerInvalidationGeneration, long operation)
  {
    if (!IsCurrentApiKeyOwner(ownerId, ownerInvalidationGeneration) || !IsCurrentApiKeySecretOperation(operation)) return;
    apiKeyListVersion++;
    var listGeneration = Volatile.Read(ref settingsLoadGeneration);
    try
    {
      // The caller's token may be the one that was cancelled.
      var page = await settingsService.FetchApiKeysAsync(CancellationToken.None).ConfigureAwait(true);
      if (IsCurrentSettingsLoad(listGeneration) && IsCurrentApiKeyOwner(ownerId, ownerInvalidationGeneration) &&
          IsCurrentApiKeySecretOperation(operation)) ReplaceApiKeyPage(page);
    }
    catch (Exception ex) when (ex is VouchaApiException or HttpRequestException or OperationCanceledException)
    {
      // The first failure is already shown.
    }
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
