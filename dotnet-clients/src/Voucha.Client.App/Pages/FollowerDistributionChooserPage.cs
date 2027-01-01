using Microsoft.Maui.ApplicationModel;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.FollowerDistributions;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.App.Pages;

internal sealed class FollowerDistributionChooserPage : ContentPage
{
  private readonly FollowerDistributionViewModel state;
  private readonly string target;
  private readonly ISessionStore session;
  private readonly TaskCompletionSource<string?> choice = new(TaskCreationOptions.RunContinuationsAsynchronously);
  private readonly Label status = new() { AutomationId = "follower-chooser-status" };
  private readonly Button share = new() { Text = T(UiMessageKey.NativeSwiftFollowerDistributionShareWithFollowers) };
  private readonly Button note = new() { Text = T(UiMessageKey.SharedShareWithNote) };
  private readonly Button send = new() { Text = T(UiMessageKey.NativeSwiftFollowerDistributionSendToFollowers) };
  private readonly Button retry = new() { Text = T(UiMessageKey.NativeCommonRetry) };
  private readonly Button cancel = new() { Text = T(UiMessageKey.CommonCancel) };
  private CancellationTokenSource? lookup;
  private bool disappeared;

  public FollowerDistributionChooserPage(FollowerDistributionViewModel state, string target, ISessionStore session)
  {
    this.state = state;
    this.target = target;
    this.session = session;
    share.Clicked += (_, _) => { if (state.CanShare) Finish(share.Text); };
    note.Clicked += (_, _) => { if (state.CanShare) Finish(note.Text); };
    send.Clicked += (_, _) => Finish(send.Text);
    cancel.Clicked += (_, _) => Finish(null);
    retry.Clicked += async (_, _) => await LoadAudienceAsync();
    Content = new ScrollView
    {
      Content = new VerticalStackLayout
      {
        Padding = 20, Spacing = 10, Children = { status, share, note, retry, send, cancel },
      },
    };
    Refresh();
  }

  private static string T(UiMessageKey key) => UiCopy.Localize(key);
  internal Task<string?> Choice => choice.Task;

  public async Task<string?> ShowAsync(INavigation navigation, bool checkOnOpen)
  {
    var subscription = new SessionChangedSubscription();
    subscription.TryAttach(session, OnSessionChanged);
    try
    {
      if (checkOnOpen) _ = LoadAudienceAsync();
      else Refresh();
      if (Choice.IsCompleted) return null;
      await navigation.PushModalAsync(this);
      var selected = await Choice;
      if (disappeared || navigation.ModalStack.LastOrDefault() != this) return null;
      await navigation.PopModalAsync();
      return state.IsCurrent ? selected : null;
    }
    finally
    {
      subscription.TryDetach(session, OnSessionChanged);
      Finish(null);
    }
  }

  internal async Task LoadAudienceAsync()
  {
    if (lookup is not null || Choice.IsCompleted) return;
    using var source = new CancellationTokenSource();
    lookup = source;
    var pending = state.CheckAudienceAsync(source.Token);
    Refresh();
    try { await pending; }
    finally
    {
      lookup = null;
      Refresh();
    }
  }

  private void Refresh()
  {
    if (Choice.IsCompleted) return;
    if (!state.IsCurrent) { Finish(null); return; }
    retry.IsVisible = !state.CanShare && !state.IsCheckingAudience;
    status.Text = state.IsCheckingAudience ? T(UiMessageKey.NativeDotnetResidualLoading)
        : state.CanShare ? FollowerDistributionActions.ActionTitle(state)
        : state.Error is null ? T(UiMessageKey.NativeSwiftFollowerDistributionUnableToShare)
        : state.FailureMessage(true, UiCopy.CurrentLocalization);
    share.IsEnabled = note.IsEnabled = state.CanShare;
  }

  private void Finish(string? action)
  {
    if (Choice.IsCompleted) return;
    if (!state.IsCurrent) action = null;
    // Fence the lookup before cancellation so a late result cannot change a direct send.
    if (state.IsCurrent && (action is null || action == send.Text)) state.Reset(target);
    choice.TrySetResult(action);
    lookup?.Cancel();
  }

  private void OnSessionChanged(object? sender, SessionChangedEventArgs args) =>
      MainThread.BeginInvokeOnMainThread(Refresh);

  protected override void OnDisappearing()
  {
    disappeared = true;
    Finish(null);
    base.OnDisappearing();
  }
}
