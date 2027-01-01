using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Settings;

namespace Voucha.Client.Core.FollowerDistributions;

public sealed partial class FollowerDistributionViewModel
{
  private UiMessageKey? verifiedAudience;
  private string? cachedVisibility;

  public bool IsCheckingAudience { get; private set; }
  public UiMessageKey? ProfileAudience => IsCurrent && cachedVisibility == sessionStore.Current.Identity?.SharesVisibility
      ? verifiedAudience : null;

  public async Task CheckAudienceAsync(CancellationToken cancellationToken = default)
  {
    if (!IsCurrent || IsCheckingAudience || IsSending || IsSharing || accepted) return;
    var generation = recipientLimitGeneration;
    var localVisibility = sessionStore.Current.Identity?.SharesVisibility;
    IsCheckingAudience = true;
    Error = null;
    verifiedAudience = null;
    try
    {
      var response = await client.SendAsync<MyIdentityResponse>(
          VouchaApiEndpoints.MyIdentity() with { ExpectedSessionEpoch = actor.NativeSessionEpoch },
          cancellationToken).ConfigureAwait(true);
      if (!IsCurrent || generation != recipientLimitGeneration || cancellationToken.IsCancellationRequested) return;
      if (response.Identity is not { SuspendedAt: null, SharesVisibility: { } visibility } identity ||
          identity.Id != actor.Identity?.Id || localVisibility != sessionStore.Current.Identity?.SharesVisibility ||
          SettingsOptionSets.AudienceOptions.FirstOrDefault(option => option.Value == visibility).LabelText.Key is not { } key)
        throw new InvalidDataException();

      cachedVisibility = localVisibility;
      verifiedAudience = key;
    }
    catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or UnauthorizedAccessException or InvalidDataException)
    {
      if (IsCurrent && generation == recipientLimitGeneration) Error = ex;
    }
    finally
    {
      if (generation == recipientLimitGeneration) IsCheckingAudience = false;
    }
  }

  public async Task<bool> ShareAsync(CancellationToken cancellationToken = default)
  {
    if (!CanShare) return false;
    var generation = recipientLimitGeneration;
    var displayed = ProfileAudience;
    var draft = Note;
    await CheckAudienceAsync(cancellationToken).ConfigureAwait(true);
    if (generation != recipientLimitGeneration || !CanShare || ProfileAudience != displayed ||
        draft != Note || cancellationToken.IsCancellationRequested) return false;
    return await DistributeAsync(true, cancellationToken).ConfigureAwait(true);
  }
}
