using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Settings;

public sealed partial class SignInMethodsViewModel
{
  private readonly PasskeyRegistrationRecovery? recovery;
  private readonly string? recoveryKey;
  private bool checkRequired;
  private bool showPasskeyLimit;
  public bool ShowPasskeyLimit
  {
    get => showPasskeyLimit;
    private set => SetProperty(ref showPasskeyLimit, value);
  }

  public bool CanAddPasskey => CanAct && recoveryKey is not null && !checkRequired;

  private void CheckFailed()
  {
    if (!IsCurrent()) return;
    checkRequired = true;
    loadFailed = true;
    Status = UiMessageKey.SettingsPasskeyRegistrationCheckFailed;
  }

  // A credential ID is not a server method ID. Present all current methods for review
  // without guessing whether a matching label or an extra row proves success.
  private async Task<bool> CheckRegistrationAsync()
  {
    if (recoveryKey is null || recovery is null) return false;
    try
    {
      if (recovery.Pending(recoveryKey) is not { } marker)
      {
        checkRequired = false;
        return false;
      }
      checkRequired = true;
      var methods = new List<SignInMethod>();
      var cursors = new HashSet<string>();
      string? after = null;
      while (IsCurrent())
      {
        var endpoint = VouchaApiEndpoints.SignInMethods(true, after) with { ExpectedSessionEpoch = member.Epoch };
        var result = await client.SendAsync<SignInMethodPage>(endpoint, lifetime.Token).ConfigureAwait(true);
        if (!IsCurrent()) return true;
        if (result?.PageInfo is null || result.Results is null ||
            result.Results.Any(method => string.IsNullOrWhiteSpace(method?.Id)))
          throw new InvalidOperationException("Missing registered methods.");
        methods.AddRange(result.Results);
        if (!result.PageInfo.HasMorePages) break;
        after = result.PageInfo.EndCursor;
        if (string.IsNullOrEmpty(after) || !cursors.Add(after) || cursors.Count >= 100)
          throw new InvalidOperationException("Invalid passkey continuation.");
      }
      if (!IsCurrent()) return true;
      page.Reset(methods);
      page.RestoreContinuation(null, false);
      Status = marker.StartsWith("refused:", StringComparison.Ordinal)
          ? UiMessageKey.SettingsPasskeyRegistrationRefused : UiMessageKey.SettingsPasskeyRegistrationUnknown;
      if (!IsCurrent()) return true;
      recovery.Acknowledge(recoveryKey, marker);
      checkRequired = false;
      loadFailed = false;
      ShowPasskeyLimit = marker.StartsWith("refused:limit:", StringComparison.Ordinal);
    }
    catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException ||
        IsStorageFailure(ex))
    {
      CheckFailed();
    }
    return true;
  }

  private static bool IsStorageFailure(Exception error) =>
      error is InvalidOperationException or IOException or UnauthorizedAccessException or NotSupportedException
          or System.Runtime.InteropServices.COMException;
}
