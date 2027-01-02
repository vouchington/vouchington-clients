using System.Diagnostics.CodeAnalysis;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Settings;

public sealed partial class SettingsViewModel
{
  [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Settings load failures surface in view state.")]
  private async Task LoadSettingsContentAsync(
      string userIdOrSlug, (string? AccountId, long Epoch)? member, int generation, CancellationToken cancellationToken)
  {
    try
    {
      var profileTask = settingsService.FetchMyProfileAsync(cancellationToken);
      var profileLinksTask = settingsService.FetchProfileLinksAsync(cancellationToken);
      var listVersion = apiKeyListVersion;
      var apiKeysTask = settingsService.FetchApiKeysAsync(cancellationToken);
      var sessionsTask = settingsService.FetchAuthSessionsAsync(cancellationToken);
      var membershipPlansTask = settingsService.FetchMembershipPlansAsync(cancellationToken);
      var membershipOverviewTask = settingsService.FetchMembershipOverviewAsync(cancellationToken);
      var pushSubscriptionsTask = settingsService.FetchPushSubscriptionsAsync(cancellationToken);
      var dataRequestTask = settingsService.FetchUserDataRequestAsync(userIdOrSlug, cancellationToken);

      await Task.WhenAll(
          profileTask,
          profileLinksTask,
          apiKeysTask,
          sessionsTask,
          membershipPlansTask,
          membershipOverviewTask,
          pushSubscriptionsTask,
          dataRequestTask).ConfigureAwait(true);
      if (!IsCurrentSettingsLoad(generation)) return;

      var profile = (await profileTask.ConfigureAwait(true)).Profile;
      ProfileMarkdown = profile.Markdown ?? string.Empty;
      ProfileSummary = ProfileMarkdown.Length == 0
          ? localization.Localize(UiMessageKey.NativeDotnetProfileNoProfileBio)
          : localization.Format(
              UiMessageKey.NativeDotnetSettingsCharacterCount,
              ("count", ProfileMarkdown.Length));

      ProfileLinks = (await profileLinksTask.ConfigureAwait(true)).Results;
      var apiKeysResponse = await apiKeysTask.ConfigureAwait(true);
      var sessionsResponse = await sessionsTask.ConfigureAwait(true);
      if (listVersion == apiKeyListVersion) ReplaceApiKeyPage(apiKeysResponse);
      ReplaceSessionPage(sessionsResponse);

      var plansResponse = await membershipPlansTask.ConfigureAwait(true);
      var overview = await membershipOverviewTask.ConfigureAwait(true);
      if (overview is not null)
      {
        if (member?.AccountId == userIdOrSlug && member == sessionStore?.Current.MemberBinding &&
            !cancellationToken.IsCancellationRequested)
          managementOwner = member;
        ApplyNativeMembershipOverview(overview, plansResponse.BenefitCatalog);
      }
      else
      {
        MembershipOverview = null;
        MembershipLifecycleLines = [];
        var membership = await settingsService.FetchMembershipAsync(cancellationToken).ConfigureAwait(true);
        if (!IsCurrentSettingsLoad(generation)) return;
        var plans = plansResponse.Plans;
        Membership = membership?.Membership;
        UpdateMembershipSummary();
        MembershipPlanOptions = BuildMembershipPlanOptions(plans, Membership, plansResponse.BenefitCatalog);
      }

      ReplacePushSubscriptionPage(await pushSubscriptionsTask.ConfigureAwait(true));

      DataRequest = await dataRequestTask.ConfigureAwait(true);
    }
    catch (Exception ex)
    {
      if (IsCurrentSettingsLoad(generation))
      {
        ErrorMessage = ex.Message;
        if (ex is not OperationCanceledException)
        {
          NoteMembershipOverviewStale();
        }
      }
    }
    finally
    {
      if (IsCurrentSettingsLoad(generation))
      {
        settingsContentLoadCompleted = true;
        UpdateSettingsLoadingState();
      }
    }
  }
}
