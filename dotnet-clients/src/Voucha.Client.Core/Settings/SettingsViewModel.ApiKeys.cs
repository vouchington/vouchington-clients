#pragma warning disable CA1031
using Voucha.Client.Core.Api;

namespace Voucha.Client.Core.Settings;

public sealed partial class SettingsViewModel
{
  public async Task CreateApiKeyAsync(CancellationToken cancellationToken = default)
  {
    if (IsApiKeySecretOperationBusy) return;
    if (!CanCreateApiKey)
    {
      SetCredentialNotice(Localization.UiMessageKey.NativeCredentialsInvalidSelection);
      return;
    }
    var ownerId = currentUserIdOrSlug;
    var ownerInvalidationGeneration = Volatile.Read(ref apiKeyOwnerInvalidationGeneration);
    if (ownerId is null || Volatile.Read(ref settingsIdentityLoadGeneration) != Volatile.Read(ref settingsLoadGeneration)) return;
    if (!TryBeginApiKeySecretOperation(out var secretOperation)) return;
    // Read the member's choices before the confirmation so a retry sends what they asked for.
    var (label, type, scopes, lifetimeDays) = (ApiKeyLabel, ApiKeyType, SelectedApiKeyScopes, ApiKeyLifetimeDays);
    try
    {
      var response = await IssueApiKeyAsync(
          () => settingsService.CreateApiKeyAsync(label, type, scopes, lifetimeDays, cancellationToken),
          ownerId, ownerInvalidationGeneration, secretOperation).ConfigureAwait(true);
      if (response is null || !IsCurrentApiKeyOwner(ownerId, ownerInvalidationGeneration) ||
          !IsCurrentApiKeySecretOperation(secretOperation)) return;
      ApiKeyLabel = string.Empty;
      ClearApiKeyChoices();
      await LoadAsync(cancellationToken).ConfigureAwait(true);
      PublishOrHoldCreatedApiKeySecret(ownerId, response.RawKey, ownerInvalidationGeneration, secretOperation);
    }
    catch (Exception ex)
    {
      var unknown = IsApiKeyResultUnknown(ex);
      if (ex is VouchaApiException { StatusCode: System.Net.HttpStatusCode.Unauthorized } &&
          IsCurrentApiKeySecretOperation(secretOperation))
        InvalidateApiKeyOwnerIdentityIfCurrent(ownerInvalidationGeneration);
      else if (IsCurrentApiKeyOwner(ownerId, ownerInvalidationGeneration) &&
               IsCurrentApiKeySecretOperation(secretOperation))
      {
        if (unknown) ShowApiKeyResultUnknown();
        else ErrorMessage = ex.Message;
      }
      if (unknown)
        await RefreshApiKeysAfterUnknownResultAsync(ownerId, ownerInvalidationGeneration, secretOperation).ConfigureAwait(true);
    }
    finally
    {
      CompleteApiKeySecretOperation(secretOperation);
    }
  }

  public void DismissApiKeySecret()
  {
    if (ApiKeySecret is null) return;
    retainedApiKeyDisclosure = null;
    ApiKeySecret = null;
    NotifyApiKeySecretAdmission();
  }

  private Localization.UiMessageKey? apiKeyRotationNoticeKey;

  public string? ApiKeyRotationNotice => apiKeyRotationNoticeKey is { } key ? localization.Localize(key) : null;

  private readonly Dictionary<string, long> rotatingApiKeyIds = new(StringComparer.Ordinal);
  private long apiKeyRotationSequence;

  public async Task RotateApiKeyAsync(ApiKey apiKey, CancellationToken cancellationToken = default)
  {
    ArgumentNullException.ThrowIfNull(apiKey);
    if (Volatile.Read(ref settingsViewModelDisposed) != 0) return;
    var generation = Volatile.Read(ref settingsLoadGeneration);
    var ownerId = currentUserIdOrSlug;
    if (ownerId is null || Volatile.Read(ref settingsIdentityLoadGeneration) != generation) return;
    if (apiKey.RevokedAt is not null || apiKey.ReplacedByApiKeyId is not null ||
        apiKey.ExpiresAt <= now() || rotatingApiKeyIds.ContainsKey(apiKey.Id) ||
        !TryBeginApiKeySecretOperation(out var secretOperation)) return;
    var rotation = unchecked(++apiKeyRotationSequence);
    rotatingApiKeyIds.Add(apiKey.Id, rotation);
    var ownerInvalidationGeneration = Volatile.Read(ref apiKeyOwnerInvalidationGeneration);
    apiKeyRotationNoticeKey = null;
    OnPropertyChanged(nameof(ApiKeyRotationNotice));
    var issued = false;
    try
    {
      var response = await IssueApiKeyAsync(
          () => settingsService.RotateApiKeyAsync(apiKey.Id, cancellationToken),
          ownerId, ownerInvalidationGeneration, secretOperation).ConfigureAwait(true);
      issued = response is not null;
      if (response is null || !PublishOrHoldRotatedApiKeySecret(ownerId, response.RawKey,
              ownerInvalidationGeneration, secretOperation)) return;
      apiKeyRotationNoticeKey = Localization.UiMessageKey.NativeApiKeysRotated;
      OnPropertyChanged(nameof(ApiKeyRotationNotice));
      // A reload already in flight may hold the list from before the rotation, so it must not apply it.
      apiKeyListVersion++;
      // A reload that starts after this read holds a newer list than the one it returns.
      var listGeneration = Volatile.Read(ref settingsLoadGeneration);
      try
      {
        var page = await settingsService.FetchApiKeysAsync(cancellationToken).ConfigureAwait(true);
        if (IsCurrentSettingsLoad(listGeneration) && IsCurrentApiKeyOwner(ownerId, ownerInvalidationGeneration) &&
            IsCurrentApiKeySecretOperation(secretOperation)) ReplaceApiKeyPage(page);
      }
      catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
      {
        if (ex is VouchaApiException { StatusCode: System.Net.HttpStatusCode.Unauthorized })
        {
          if (IsCurrentApiKeySecretOperation(secretOperation))
            InvalidateApiKeyOwnerIdentityIfCurrent(ownerInvalidationGeneration);
          return;
        }
        if (IsCurrentSettingsLoad(listGeneration) && IsCurrentApiKeyOwner(ownerId, ownerInvalidationGeneration) &&
            IsCurrentApiKeySecretOperation(secretOperation))
          ApiKeys = [response.ApiKey, .. ApiKeys.Where(key => key.Id != apiKey.Id && key.Id != response.ApiKey.Id)];
      }
    }
    catch (VouchaApiException ex) when (ex.StatusCode is System.Net.HttpStatusCode.NotFound or System.Net.HttpStatusCode.Conflict)
    {
      if (!IsCurrentApiKeyOwner(ownerId, ownerInvalidationGeneration) ||
          !IsCurrentApiKeySecretOperation(secretOperation)) return;
      apiKeyRotationNoticeKey = ex.StatusCode == System.Net.HttpStatusCode.NotFound
          ? Localization.UiMessageKey.NativeApiKeysRotationNotFound
          : Localization.UiMessageKey.NativeApiKeysRotationConflict;
      OnPropertyChanged(nameof(ApiKeyRotationNotice));
      // A reload already in flight may hold the list from before the rotation, so it must not apply it.
      apiKeyListVersion++;
      // A reload that starts after this read holds a newer list than the one it returns.
      var listGeneration = Volatile.Read(ref settingsLoadGeneration);
      try
      {
        var page = await settingsService.FetchApiKeysAsync(cancellationToken).ConfigureAwait(true);
        if (IsCurrentSettingsLoad(listGeneration) && IsCurrentApiKeyOwner(ownerId, ownerInvalidationGeneration) &&
            IsCurrentApiKeySecretOperation(secretOperation)) ReplaceApiKeyPage(page);
      }
      catch (Exception fetchException) when (!cancellationToken.IsCancellationRequested)
      {
        if (fetchException is VouchaApiException { StatusCode: System.Net.HttpStatusCode.Unauthorized })
        {
          if (IsCurrentApiKeySecretOperation(secretOperation))
            InvalidateApiKeyOwnerIdentityIfCurrent(ownerInvalidationGeneration);
        }
      }
    }
    catch (Exception ex)
    {
      if (ex is VouchaApiException { StatusCode: System.Net.HttpStatusCode.Unauthorized })
      {
        if (IsCurrentApiKeySecretOperation(secretOperation))
          InvalidateApiKeyOwnerIdentityIfCurrent(ownerInvalidationGeneration);
      }
      var unknown = IsApiKeyResultUnknown(ex);
      if (IsCurrentApiKeyOwner(ownerId, ownerInvalidationGeneration) &&
          IsCurrentApiKeySecretOperation(secretOperation))
      {
        // Once the key arrived, a later failure does not leave the result in doubt.
        if (unknown && !issued) ShowApiKeyResultUnknown();
        else ErrorMessage = ex.Message;
      }
      if (unknown)
        await RefreshApiKeysAfterUnknownResultAsync(ownerId, ownerInvalidationGeneration, secretOperation).ConfigureAwait(true);
    }
    finally
    {
      if (rotatingApiKeyIds.TryGetValue(apiKey.Id, out var active) && active == rotation)
        rotatingApiKeyIds.Remove(apiKey.Id);
      CompleteApiKeySecretOperation(secretOperation);
    }
  }

  public async Task RevokeApiKeyAsync(ApiKey apiKey, CancellationToken cancellationToken = default)
  {
    ArgumentNullException.ThrowIfNull(apiKey);
    try
    {
      await settingsService.DeleteApiKeyAsync(apiKey.Id, cancellationToken).ConfigureAwait(true);
      RemoveApiKeyFromPage(apiKey.Id);
    }
    catch (Exception ex)
    {
      ErrorMessage = ex.Message;
    }
  }
}
#pragma warning restore CA1031
