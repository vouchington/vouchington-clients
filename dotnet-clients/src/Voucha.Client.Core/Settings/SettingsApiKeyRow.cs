using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Settings;

public sealed record SettingsApiKeyRow(
    ApiKey ProtocolValue,
    UiText TypeText,
    IUiLocalization Localization,
    bool IsAdministrator,
    bool IsSecretOperationBusy = false,
    Func<DateTimeOffset>? Now = null)
{
  public string Label => ProtocolValue.Label;

  public string Prefix => ProtocolValue.Prefix;

  public string LocalizedApiKeyType => Localization.Resolve(TypeText);

  public string Permissions => Localization.Resolve(UiText.ProtocolValue(string.Join(", ", ProtocolValue.Permissions)));

  public bool IsAdministratorInvalid => IsAdministrator &&
      (ProtocolValue.ExpiresAt is null || ProtocolValue.ExpiresAt - ProtocolValue.CreatedAt > TimeSpan.FromDays(90));

  public bool CanRotate => ProtocolValue.RevokedAt is null && ProtocolValue.ReplacedByApiKeyId is null &&
      (ProtocolValue.ExpiresAt is null || ProtocolValue.ExpiresAt > (Now?.Invoke() ?? DateTimeOffset.UtcNow));

  public bool CanRotateNow => CanRotate && !IsSecretOperationBusy;

  public string LocalizedStatus => Localization.Localize(ProtocolValue.RevokedAt is not null
      ? UiMessageKey.NativeApiKeysRevoked
      : ProtocolValue.ReplacedByApiKeyId is not null
          ? UiMessageKey.NativeApiKeysReplaced
          : ProtocolValue.ExpiresAt <= (Now?.Invoke() ?? DateTimeOffset.UtcNow)
              ? UiMessageKey.NativeApiKeysExpired
              : IsAdministratorInvalid ? UiMessageKey.NativeApiKeysAdministratorInvalid : UiMessageKey.NativeApiKeysActive);

  public string LocalizedExpiry => ProtocolValue.ExpiresAt is { } expiry
      ? Localization.Format(UiMessageKey.NativeApiKeysExpiresAt,
          ("date", Localization.FormatDateTime(expiry, TimeZoneInfo.Local)))
      : Localization.Localize(UiMessageKey.NativeApiKeysLifetimeNone);
}
