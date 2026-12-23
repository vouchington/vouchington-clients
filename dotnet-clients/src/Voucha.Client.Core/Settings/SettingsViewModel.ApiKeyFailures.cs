#pragma warning disable CA1031
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Settings;

public sealed partial class SettingsViewModel
{
  /// <summary>
  /// Whether a failure leaves open that the server issued the key: it was not refused, and it is not
  /// known that nothing was sent.
  /// </summary>
  private static bool IsApiKeyResultUnknown(Exception error) =>
      !UnsentRequest.Is(error) &&
      !(error is VouchaApiException { StatusCode: { } status } && (int)status is >= 400 and < 500);

  private void ShowApiKeyResultUnknown()
  {
    ErrorMessage = localization.Localize(UiMessageKey.NativeApiKeysResultUnknown);
    errorMessageKey = UiMessageKey.NativeApiKeysResultUnknown;
  }

  /// <summary>The server may have issued a key: read the list again, leaving the message as it is.</summary>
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
    catch (Exception)
    {
      // The first failure is already shown.
    }
  }
}
#pragma warning restore CA1031
