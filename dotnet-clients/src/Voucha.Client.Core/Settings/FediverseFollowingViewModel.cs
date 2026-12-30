using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.FeatureFlags;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Support;

namespace Voucha.Client.Core.Settings;

public sealed class FediverseFollowingViewModel(
    ISettingsService settings,
    ISessionStore? session,
    FeatureFlagState? flags,
    string? hostname,
    IUiLocalization localization) : ObservableObject
{
  private (string? AccountId, long Epoch)? owner;
  private string? username;
  private bool loaded;
  private bool enabled;
  private bool? pending;
  private UiMessageKey? notice;
  private int revision;
  private int loadRevision;

  private bool IsCurrent => owner?.AccountId is not null && session?.Current.MemberBinding == owner;
  private bool Permitted => flags?.EffectiveFlags.GetValueOrDefault("fediverse") == true;

  public bool Visible => loaded && IsCurrent && (Permitted || enabled || pending.HasValue);
  public bool Sharing => Visible && (pending ?? enabled);
  public bool CanToggle => Visible && !pending.HasValue && (enabled || (Permitted && !NeedsUsername));
  public bool NeedsUsername => string.IsNullOrWhiteSpace(username);
  public string? Address => Visible && !NeedsUsername && !string.IsNullOrWhiteSpace(hostname)
      ? localization.Resolve(UiText.Verbatim($"@{username}@{hostname}"))
      : null;
  public bool HasAddress => Address is not null;
  public bool HasNotice => Notice is not null;
  public string? Notice => IsCurrent && notice is { } key ? localization.Localize(key) : null;

  internal void BeginLoad()
  {
    if (!IsCurrent || !pending.HasValue)
    {
      Invalidate();
      owner = session?.Current.MemberBinding;
    }
    loadRevision = revision;
  }

  internal void Invalidate()
  {
    revision++;
    owner = null;
    loaded = false;
    pending = null;
    notice = null;
    username = null;
    enabled = false;
    Refresh();
  }

  internal void Load(string id, User user)
  {
    if (!IsCurrent || owner?.AccountId != id || user.Id != id) return;
    // A rename reload owns the saved name even when it overlaps a sharing change.
    // Its sharing snapshot can predate the PATCH in either completion order.
    username = user.Username;
    if (loadRevision == revision && !pending.HasValue)
    {
      enabled = user.FediverseFederationEnabled == true;
      loaded = true;
    }
    Refresh();
  }

  public void Refresh() => OnPropertyChanged(string.Empty);

  public async Task SaveAsync(bool value, CancellationToken cancellationToken = default)
  {
    if (!CanToggle || value == enabled || owner?.AccountId is not { } id) return;
    var request = ++revision;
    pending = value;
    notice = null;
    Refresh();
    try
    {
      if (!IsCurrent || request != revision || (value && !Permitted)) return;
      var response = await settings.UpdateUserAsync(
          id, new UpdateUserPrivacyBody(FediverseFederationEnabled: value), cancellationToken).ConfigureAwait(true);
      if (!IsCurrent || request != revision) return;
      if (response.User is not { } user || user.Id != id || user.FediverseFederationEnabled != value)
      {
        notice = UiMessageKey.ExtractedMyFediverseFollowingSaveFailed;
        return;
      }
      enabled = value;
      if (loadRevision != request) username = user.Username;
      notice = value ? UiMessageKey.ExtractedMyFediverseFollowingTurnedOn : UiMessageKey.ExtractedMyFediverseFollowingTurnedOff;
    }
    catch (Exception ex) when (ex is HttpRequestException or VouchaApiException or InvalidOperationException
        or OperationCanceledException or System.Text.Json.JsonException)
    {
      if (IsCurrent && request == revision) notice = UiMessageKey.ExtractedMyFediverseFollowingSaveFailed;
    }
    finally
    {
      if (request == revision)
      {
        revision++;
        pending = null;
        Refresh();
      }
    }
  }
}
