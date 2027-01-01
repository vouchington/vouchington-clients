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
  private readonly Label error = new() { AutomationId = "follower-distribution-error", TextColor = Colors.IndianRed };
  private readonly SessionChangedSubscription sessionChangedSubscription = new();
  private UiLocaleVersion? localeVersion;
  private bool isDismissing;
  private readonly bool share;
  private readonly Editor note = new() { AutomationId = "follower-note", AutoSize = EditorAutoSizeOption.TextChanges };
  private bool loadingLimits;
  private readonly Button retryLimits = new() { AutomationId = "follower-note-retry" };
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
    retryAudience.Clicked += async (_, _) => { if (retryAudience.IsEnabled) await CheckAudienceAsync(); };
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
    retryLimits.Clicked += async (_, _) => { if (retryLimits.IsEnabled) await LoadRecipientLimitAsync(); };
    send.Clicked += async (_, _) => await SendAsync();
    cancel.Clicked += OnCancelClicked;
    Content = new ScrollView { Content = new VerticalStackLayout { Padding = 20, Spacing = 10, Children = { disclosure, retryAudience, new HorizontalStackLayout { Children = { all, selected } }, search, selectedRecipients, recipients, more, note, noteLimit, retryLimits, error, new HorizontalStackLayout { Spacing = 8, Children = { cancel, send } } } } };
    Refresh();
  }

  private async Task SearchAsync(string value) { await state.SearchFollowersAsync(userId, value); Refresh(); }

  private async Task SendAsync()
  {
    if (isDismissing || !state.IsCurrent || !send.IsEnabled) return;
    cancel.IsEnabled = send.IsEnabled = note.IsEnabled = retryLimits.IsEnabled = false;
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
    RefreshAudience();
    note.Placeholder = T(UiMessageKey.NativeDotnetCsharpDialogsOptionalNote);
    var canEdit = state.IsCurrent && !state.IsCheckingAudience && !state.IsSending && !state.IsSharing && !isDismissing;
    note.IsEnabled = state.NoteLimit.HasValue && canEdit;
    retryLimits.Text = T(UiMessageKey.NativeCommonRetry);
    var unavailable = state.NoteLimitUnavailable && state.IsCurrent;
    noteLimit.Text = state.NoteLimit is { } max
        ? UiCopy.Format(UiMessageKey.SharedCharacterLimit, ("max", max))
        : unavailable ? T(UiMessageKey.ExtractedCommunitiesPersonalEvalsUnavailable) : string.Empty;
    send.Text = T(share ? UiMessageKey.NativeSwiftFollowerDistributionShareWithFollowers : UiMessageKey.NativeSwiftCommonSend);
    send.IsEnabled = share ? state.CanShare : state.CanSubmit;
    error.Text = state.FailureMessage(share, UiCopy.CurrentLocalization);
    RefreshRows(recipients, state.Followers, recipientRows, isSelected: false);
    RefreshRows(selectedRecipients, state.SelectedRecipients, selectedRecipientRows, isSelected: true);
    retryLimits.IsEnabled = unavailable && canEdit && !loadingLimits;
    retryLimits.IsVisible = unavailable;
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
    if (share) _ = CheckAudienceAsync();
    _ = LoadRecipientLimitAsync();
  }

  private async Task LoadRecipientLimitAsync()
  {
    if (loadingLimits || !state.IsCurrent || isDismissing) return;
    loadingLimits = true;
    retryLimits.IsEnabled = false;
    await state.LoadRecipientLimitAsync().ConfigureAwait(true);
    loadingLimits = false;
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
