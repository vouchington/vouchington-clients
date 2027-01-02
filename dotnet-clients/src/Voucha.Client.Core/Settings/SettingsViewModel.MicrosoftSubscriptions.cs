using System.Diagnostics.CodeAnalysis;

namespace Voucha.Client.Core.Settings;

public sealed partial class SettingsViewModel
{
  private static readonly Uri MicrosoftServices = new("https://account.microsoft.com/services");
  private (string? AccountId, long Epoch)? managementOwner;
  private bool openingSubscriptions;
  private bool subscriptionLaunchFailed;

  public bool IsWindows { get; init; } = OperatingSystem.IsWindows();

  public bool ShowsMicrosoftSubscriptions => IsWindows && !membershipSnapshotIsStale &&
      managementOwner is { AccountId: not null } && managementOwner == sessionStore?.Current.MemberBinding &&
      Volatile.Read(ref settingsViewModelDisposed) == 0 &&
      MembershipOverview?.Management is { Provider: "microsoft_store", Destination: "microsoft_services_subscriptions" };

  public bool CanOpenMicrosoftSubscriptions => ShowsMicrosoftSubscriptions && !openingSubscriptions;
  public bool MicrosoftSubscriptionsFailed => ShowsMicrosoftSubscriptions && subscriptionLaunchFailed;

  public void RefreshMembershipOwner()
  {
    if (managementOwner != sessionStore?.Current.MemberBinding) ClearMembershipAction();
  }

  private void ClearMembershipAction()
  {
    managementOwner = null;
    openingSubscriptions = false;
    subscriptionLaunchFailed = false;
    if (MembershipOverview is { } overview) RefreshMembershipPresentation(overview);
    NotifyMembershipAction();
  }

  private void NotifyMembershipAction()
  {
    OnPropertyChanged(nameof(ShowsMicrosoftSubscriptions));
    OnPropertyChanged(nameof(CanOpenMicrosoftSubscriptions));
    OnPropertyChanged(nameof(MicrosoftSubscriptionsFailed));
  }

  [SuppressMessage("Design", "CA1031:Do not catch general exception types",
      Justification = "System browser failures use the same localized retry state as a declined launch.")]
  public async Task OpenMicrosoftSubscriptionsAsync(Func<Uri, Task<bool>> open)
  {
    ArgumentNullException.ThrowIfNull(open);
    if (!CanOpenMicrosoftSubscriptions) return;
    var generation = Volatile.Read(ref settingsLoadGeneration);
    openingSubscriptions = true;
    subscriptionLaunchFailed = false;
    NotifyMembershipAction();
    var opened = false;
    try
    {
      if (IsCurrentSettingsLoad(generation) && ShowsMicrosoftSubscriptions)
        opened = await open(MicrosoftServices).ConfigureAwait(true);
    }
    catch (Exception)
    {
      // Do not display system browser exception text.
    }
    finally
    {
      if (IsCurrentSettingsLoad(generation))
      {
        openingSubscriptions = false;
        subscriptionLaunchFailed = ShowsMicrosoftSubscriptions && !opened;
        NotifyMembershipAction();
      }
    }
  }
}
