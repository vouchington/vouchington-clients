using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.ApplicationModel;
using Voucha.Client.App;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Navigation;
using Voucha.Client.Core.Notifications;
using Voucha.Client.Core.Support;

namespace Voucha.Client.App.Pages;

public partial class NotificationsPage : ContentPage
{
  private readonly NotificationsViewModel viewModel;
  private readonly AppShell appShell;
  private readonly ILogger<NotificationsPage> logger;
  private bool isNavigating;
  private readonly VouchaApiClient client;
  private readonly ISessionStore session;
  private CancellationTokenSource? polling;

  public NotificationsPage(
      NotificationsViewModel viewModel,
      AppShell appShell,
      VouchaApiClient client,
      ISessionStore session,
      ILogger<NotificationsPage> logger)
  {
    InitializeComponent();
    this.viewModel = viewModel;
    this.appShell = appShell;
    this.client = client;
    this.session = session;
    this.logger = logger;
    BindingContext = new NotificationsPageBinding(viewModel, () => viewModel.ReloadAsync());
    PaginationControl.LoadNextPageRequested += OnLoadNextPageRequested;
  }

  protected override async void OnAppearing()
  {
    base.OnAppearing();
    polling?.Cancel();
    using var current = new CancellationTokenSource();
    polling = current;
    try
    {
      await PageLoadGuard.RunAsync(() => Task.WhenAll(viewModel.LoadAsync(), viewModel.PollUnreadAsync(current.Token)));
    }
    finally
    {
      if (polling == current) polling = null;
    }
  }

  protected override void OnDisappearing()
  {
    polling?.Cancel();
    base.OnDisappearing();
  }

  [SuppressMessage(
      "Design",
      "CA1031:Do not catch general exception types",
      Justification = "MAUI async void event handlers must not allow load failures to escape to the dispatcher.")]
  private void OnRemainingItemsThresholdReached(object? sender, EventArgs e) =>
      PaginationControl.TryLoadAutomatically();

  private async void OnLoadNextPageRequested(object? sender, EventArgs e) =>
      await viewModel.LoadNextPageAsync().ConfigureAwait(true);

  [SuppressMessage(
      "Design",
      "CA1031:Do not catch general exception types",
      Justification = "MAUI async void event handlers must not allow mutation failures to escape to the dispatcher.")]
  private async void OnMarkReadClicked(object? sender, EventArgs e)
  {
    try
    {
      if (sender is Button { CommandParameter: NotificationRow item })
      {
        await viewModel.MarkReadAsync(item.Id);
      }
    }
    catch (Exception ex)
    {
      System.Diagnostics.Debug.WriteLine(ex);
    }
  }

  [SuppressMessage(
      "Design",
      "CA1031:Do not catch general exception types",
      Justification = "MAUI async void event handlers must not allow mutation failures to escape to the dispatcher.")]
  private async void OnNotificationTapped(object? sender, TappedEventArgs e)
  {
    if (isNavigating) return;
    isNavigating = true;
    try
    {
      var item = e.Parameter as NotificationRow ??
          (sender as Border)?.BindingContext as NotificationRow;
      if (item is not null)
      {
        var targetPath = await viewModel.ActivateAsync(item);
        if (ClaimDecisionPage.ForNotification(item, targetPath, client, session) is { } decision)
        {
          await Navigation.PushAsync(decision);
          return;
        }
        if (NotificationTargetPolicy.TryResolve(targetPath, out var target))
        {
          if (target.IsExternalWebLink)
          {
            await Launcher.Default.OpenAsync(target.Uri);
            return;
          }

          await AppLinkDispatcher.DispatchAsync(target.Uri);
        }
      }
    }
    catch (Exception ex)
    {
      System.Diagnostics.Debug.WriteLine(ex);
    }
    finally
    {
      isNavigating = false;
    }
  }

  [SuppressMessage(
      "Design",
      "CA1031:Do not catch general exception types",
      Justification = "MAUI async void event handlers must not allow mutation failures to escape to the dispatcher.")]
  private async void OnMarkAllReadClicked(object? sender, EventArgs e)
  {
    try
    {
      await viewModel.MarkAllReadAsync();
    }
    catch (Exception ex)
    {
      System.Diagnostics.Debug.WriteLine(ex);
    }
  }

  [SuppressMessage(
      "Design",
      "CA1031:Do not catch general exception types",
      Justification = "MAUI async void event handlers must not allow navigation failures to escape to the dispatcher.")]
  private async void OnNotificationSettingsClicked(object? sender, EventArgs e)
  {
    try
    {
      await NotificationSettingsInboxAction.OpenAsync(appShell);
    }
    catch (Exception ex)
    {
      LogNotificationSettingsNavigationFailed(logger, ex);
    }
  }

  [LoggerMessage(
      EventId = 1,
      Level = LogLevel.Error,
      Message = "Notification settings navigation failed.")]
  private static partial void LogNotificationSettingsNavigationFailed(
      ILogger logger,
      Exception exception);
}
