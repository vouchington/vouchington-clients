using Microsoft.Maui.ApplicationModel;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.FollowerDistributions;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core;
using Voucha.Client.Core.Support;

namespace Voucha.Client.App.Pages;

internal sealed partial class FollowerDistributionSendPage : ContentPage
{
  private readonly FollowerDistributionViewModel state;
  private readonly string userId;
  private readonly ISessionStore sessionStore;
  private readonly AppConfig config;
  private readonly EventHandler<SessionChangedEventArgs> sessionChangedHandler;
  private readonly VerticalStackLayout recipients = new()
  {
    Spacing = 6,
    AutomationId = "follower-distribution-recipient-results"
  };
  private readonly VerticalStackLayout selectedRecipients = new()
  {
    Spacing = 6,
    AutomationId = "follower-distribution-selected-recipients"
  };
  private readonly Entry search = new()
  {
    Placeholder = T(UiMessageKey.NativeSwiftFollowerDistributionSearchFollowers),
    AutomationId = "follower-distribution-search"
  };
  private readonly Button selected = new() { Text = T(UiMessageKey.NativeSwiftFollowerDistributionSelectedFollowers) };
  private readonly Button all = new() { Text = T(UiMessageKey.NativeSwiftFollowerDistributionAllFollowers) };
  private readonly Button send = new() { Text = UiCopy.Localize(UiMessageKey.NativeSwiftCommonSend) };
  private readonly Button cancel = new() { AutomationId = "follower-distribution-cancel", Text = UiCopy.Localize(UiMessageKey.CommonCancel) };
  private readonly Button more = new() { Text = T(UiMessageKey.NativeSwiftFollowerDistributionLoadMoreFollowers) };
  private readonly Label error = new() { TextColor = Colors.IndianRed };
  private readonly SessionChangedSubscription sessionChangedSubscription = new();
  private UiLocaleVersion? localeVersion;
  private bool isDismissing;
  private readonly bool share;
  private readonly Editor note = new() { AutomationId = "follower-note", AutoSize = EditorAutoSizeOption.TextChanges };
  private readonly Label noteLimit = new() { AutomationId = "follower-note-limit" };
  private readonly Label disclosure = new() { AutomationId = "follower-profile-audience" };

  public FollowerDistributionSendPage(
      FollowerDistributionViewModel state,
      string userId,
      ISessionStore sessionStore,
      AppConfig config,
      bool share = false)
  {
    this.state = state; this.userId = userId; this.sessionStore = sessionStore; this.config = config;
    this.share = share;
    all.IsVisible = selected.IsVisible = !share;
    disclosure.IsVisible = share;
    note.TextChanged += (_, args) => { state.Note = args.NewTextValue; Refresh(); };
    sessionChangedHandler = (_, args) =>
    {
      if (args.Snapshot.Identity?.Id != userId || !state.IsCurrent)
        MainThread.BeginInvokeOnMainThread(() => _ = DismissAsync());
    };

    all.Clicked += (_, _) => { state.SetAudience(false); Refresh(); };
    selected.Clicked += async (_, _) =>
    {
      state.SetAudience(true);
      Refresh();
      await state.SearchFollowersAsync(userId, search.Text ?? string.Empty);
      Refresh();
    };
    search.TextChanged += (_, args) => _ = SearchAsync(args.NewTextValue ?? string.Empty);
    more.Clicked += async (_, _) => { await state.LoadMoreFollowersAsync(); Refresh(); };
    send.Clicked += async (_, _) => await SendAsync();
    cancel.Clicked += OnCancelClicked;
    Content = new ScrollView { Content = new VerticalStackLayout { Padding = 20, Spacing = 10, Children = { disclosure, new HorizontalStackLayout { Children = { all, selected } }, search, selectedRecipients, recipients, more, note, noteLimit, error, new HorizontalStackLayout { Spacing = 8, Children = { cancel, send } } } } };
    Refresh();
  }

  private async Task SearchAsync(string value) { await state.SearchFollowersAsync(userId, value); Refresh(); }

  private async Task SendAsync()
  {
    if (isDismissing || !state.IsCurrent || !send.IsEnabled) return;
    cancel.IsEnabled = send.IsEnabled = note.IsEnabled = false;
    if (share)
    {
      if (await state.ShareAsync())
      {
        await FollowerDistributionActions.OfferWithdrawalAsync(this, state);
        if (state.IsCurrent) await DismissAsync();
        return;
      }
    }
    else if (await state.SubmitAsync()) { await DismissAsync(); return; }
    Refresh();
    cancel.IsEnabled = state.IsCurrent && !isDismissing;
  }

  private async void OnCancelClicked(object? sender, EventArgs args)
  {
    if (cancel.IsEnabled) await DismissAsync().ConfigureAwait(true);
  }

  private async Task DismissAsync()
  {
    if (isDismissing) return;
    isDismissing = true;
    await Navigation.PopModalAsync().ConfigureAwait(true);
  }

  private void Refresh()
  {
    search.IsVisible = state.IsSelectedAudience;
    selectedRecipients.IsVisible = state.IsSelectedAudience && state.SelectedRecipients.Count > 0;
    recipients.IsVisible = state.IsSelectedAudience;
    more.IsVisible = state.IsSelectedAudience && state.HasMore;
    Title = T(share ? UiMessageKey.SharedShareWithNote : UiMessageKey.NativeSwiftFollowerDistributionSendToFollowers);
    if (share) disclosure.Text = FollowerDistributionActions.ActionTitle(state);
    note.Placeholder = T(UiMessageKey.NativeDotnetCsharpDialogsOptionalNote);
    note.IsEnabled = state.NoteLimit.HasValue && !state.IsSending && !state.IsSharing;
    noteLimit.Text = state.NoteLimit is { } max ? UiCopy.Format(UiMessageKey.SharedCharacterLimit, ("max", max)) : string.Empty;
    send.Text = T(share ? UiMessageKey.NativeSwiftFollowerDistributionShareWithFollowers : UiMessageKey.NativeSwiftCommonSend);
    send.IsEnabled = share ? state.CanShare : state.CanSubmit;
    error.Text = state.Error is null
        ? string.Empty
        : T(share ? UiMessageKey.NativeSwiftFollowerDistributionUnableToShare : UiMessageKey.NativeSwiftFollowerDistributionUnableToSend);
    RefreshRows(recipients, state.Followers, recipientRows, isSelected: false);
    RefreshRows(selectedRecipients, state.SelectedRecipients, selectedRecipientRows, isSelected: true);
  }

  private void OnLocaleVersionChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args) =>
      Refresh();

  private static string Name(User user) =>
      UiCopy.Resolve(AccountNames.Label(user.DisplayAccount?.Name, user.Name, user.Username));
  private static string T(UiMessageKey key) => UiCopy.Localize(key);

  protected override void OnAppearing()
  {
    base.OnAppearing();
    AttachSessionChanged();
    AttachLocaleChanged();
    _ = LoadRecipientLimitAsync();
  }

  private async Task LoadRecipientLimitAsync()
  {
    await state.LoadRecipientLimitAsync().ConfigureAwait(true);
    Refresh();
  }

  protected override void OnDisappearing()
  {
    DetachSessionChanged();
    DetachLocaleChanged();
    note.Text = string.Empty;
    state.Dispose();
    base.OnDisappearing();
  }

  private void AttachLocaleChanged()
  {
    DetachLocaleChanged();
    localeVersion = UiCopy.LocaleVersion;
    if (localeVersion is not null) localeVersion.PropertyChanged += OnLocaleVersionChanged;
  }

  private void DetachLocaleChanged()
  {
    if (localeVersion is not null) localeVersion.PropertyChanged -= OnLocaleVersionChanged;
  }

  private void AttachSessionChanged() =>
      sessionChangedSubscription.TryAttach(sessionStore, sessionChangedHandler);

  private void DetachSessionChanged() =>
      sessionChangedSubscription.TryDetach(sessionStore, sessionChangedHandler);
}
