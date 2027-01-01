using Microsoft.Extensions.DependencyInjection;
using Voucha.Client.Core;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.FollowerDistributions;
using Voucha.Client.Core.Friends;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.App.Pages;

internal static class FollowerDistributionActions
{
  private static string T(UiMessageKey key) => UiCopy.Localize(key);

  public static bool CanSendPost(ISessionStore sessionStore, string? creatorId, string? postType, string? parentId, string? privacy, string? broadcast) =>
      sessionStore.Current.IsAuthenticated && sessionStore.Current.Identity?.Id is { } userId &&
      !string.Equals(userId, creatorId, StringComparison.Ordinal) &&
      FollowerDistributionEligibility.IsPublicTopLevelPost(postType, parentId, privacy, broadcast);

  public static bool CanSendRssItem(ISessionStore sessionStore) => sessionStore.Current.IsAuthenticated;
  public static async Task ShowAsync(Page page, IServiceProvider services, ISessionStore sessionStore, FollowerDistributionTargetKind kind, string id)
  {
    var userId = sessionStore.Current.Identity?.Id;
    if (!sessionStore.Current.IsAuthenticated || string.IsNullOrWhiteSpace(userId)) return;
    var state = new FollowerDistributionViewModel(services.GetRequiredService<IFriendsService>(),
        services.GetRequiredService<VouchaApiClient>(), kind, id, sessionStore);
    state.ReplaceContext(userId, kind, id);
    var presented = false;
    try
    {
      var share = T(UiMessageKey.NativeSwiftFollowerDistributionShareWithFollowers);
      var note = T(UiMessageKey.SharedShareWithNote);
      var send = T(UiMessageKey.NativeSwiftFollowerDistributionSendToFollowers);
      var checkOnOpen = true;
      while (state.IsCurrent)
      {
        var choice = await ChooseAsync(state, id, checkOnOpen, async (title, options) =>
            await page.DisplayActionSheetAsync(title, T(UiMessageKey.CommonCancel), null, options));
        checkOnOpen = false;
        if (!state.IsCurrent) return;
        if (choice == share && sessionStore.Current.IsAuthenticated && sessionStore.Current.Identity?.Id == userId)
        {
          if (await state.ShareAsync()) await OfferWithdrawalAsync(page, state);
          else if (state.IsCurrent)
          {
            if (state.Error is null || state.ProfileAudience is null) continue;
            await page.DisplayAlertAsync(T(UiMessageKey.NativeSwiftFollowerDistributionActions),
                state.FailureMessage(true, UiCopy.CurrentLocalization), T(UiMessageKey.NativeDotnetCsharpOk));
          }
          return;
        }
        if (choice != send && (choice != note || !state.CanShare)) return;
        await page.Navigation.PushModalAsync(new FollowerDistributionSendPage(
            state, userId, sessionStore, services.GetRequiredService<AppConfig>(), share: choice == note));
        presented = true;
        return;
      }
    }
    finally { if (!presented) state.Dispose(); }
  }

  internal static async Task<string?> ChooseAsync(FollowerDistributionViewModel state, string id, bool checkOnOpen,
      Func<string, string[], Task<string?>> choose)
  {
    var share = T(UiMessageKey.NativeSwiftFollowerDistributionShareWithFollowers);
    var note = T(UiMessageKey.SharedShareWithNote);
    var send = T(UiMessageKey.NativeSwiftFollowerDistributionSendToFollowers);
    var retry = T(UiMessageKey.NativeCommonRetry);
    while (state.IsCurrent)
    {
      using var lookup = new CancellationTokenSource();
      var audience = checkOnOpen ? state.CheckAudienceAsync(lookup.Token) : Task.CompletedTask;
      var pending = !audience.IsCompleted;
      var title = pending ? T(UiMessageKey.NativeDotnetResidualLoading)
          : state.CanShare ? ActionTitle(state)
          : state.Error is null ? T(UiMessageKey.NativeSwiftFollowerDistributionUnableToShare)
          : state.FailureMessage(true, UiCopy.CurrentLocalization);
      var choice = await choose(title, pending || state.CanShare ? [share, note, send] : [retry, send]);
      if (!state.IsCurrent || (choice != share && choice != note && choice != retry))
      {
        // Invalidate the read before cancellation so even a late reply cannot touch the send draft.
        if (state.IsCurrent) state.Reset(id);
        await lookup.CancelAsync();
        return state.IsCurrent && choice == send ? send : null;
      }

      await audience;
      if (!state.IsCurrent) return null;
      checkOnOpen = choice == retry;
      // A quick share chosen while loading has not yet shown the profile audience.
      if (checkOnOpen || !state.CanShare || (pending && choice == share)) continue;
      return choice;
    }
    return null;
  }

  internal static string ActionTitle(FollowerDistributionViewModel state) =>
      state.ProfileAudience is { } key
          ? UiCopy.Format(UiMessageKey.SharedProfileAudience, ("audience", T(key)))
          : T(UiMessageKey.NativeSwiftFollowerDistributionActions);

  internal static Task OfferWithdrawalAsync(Page page, FollowerDistributionViewModel state)
  {
    var delete = T(UiMessageKey.SharedDeleteShare);
    var ok = T(UiMessageKey.NativeDotnetCsharpOk);
    return OfferWithdrawalAsync(state,
        async () => await page.DisplayActionSheetAsync(T(UiMessageKey.SharedProfileShares), ok, delete) == delete,
        () => page.DisplayAlertAsync(delete, T(UiMessageKey.NativeSwiftModerationReportsActionFailed), ok));
  }

  internal static async Task OfferWithdrawalAsync(
      FollowerDistributionViewModel state, Func<Task<bool>> confirm, Func<Task> showFailure)
  {
    while (state.CanWithdraw && await confirm() && state.CanWithdraw)
    {
      if (await state.WithdrawAsync() || !state.CanWithdraw) return;
      await showFailure();
    }
  }
}
