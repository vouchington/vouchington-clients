using Microsoft.Extensions.DependencyInjection;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Content;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.App.Pages;

internal interface IDeliveryReportHost
{
  DeliveryReports Reports { get; }
  IServiceProvider? Services { get; }
}

public partial class PostsPage : IDeliveryReportHost
{
  private DeliveryReports? deliveryReports;
  DeliveryReports IDeliveryReportHost.Reports => deliveryReports ??= new(sessionStore);
  IServiceProvider IDeliveryReportHost.Services => serviceProvider;
}

public partial class NewsFeedsPage : IDeliveryReportHost
{
  private DeliveryReports? deliveryReports;
  DeliveryReports IDeliveryReportHost.Reports => deliveryReports ??= new(sessionStore);
  IServiceProvider IDeliveryReportHost.Services => serviceProvider;
}

public partial class NotificationsPage : IDeliveryReportHost
{
  private DeliveryReports? deliveryReports;
  DeliveryReports IDeliveryReportHost.Reports => deliveryReports ??= new(session);
  IServiceProvider? IDeliveryReportHost.Services => Handler?.MauiContext?.Services;
}

public sealed class DeliveryReportButton : Button
{
  public static readonly BindableProperty HostProperty = BindableProperty.Create(
      nameof(Host), typeof(Page), typeof(DeliveryReportButton), propertyChanged: Refresh);

  public static readonly BindableProperty TargetProperty = BindableProperty.Create(
      nameof(Target), typeof(ReportableNote), typeof(DeliveryReportButton), propertyChanged: Refresh);

  public Page? Host
  {
    get => (Page?)GetValue(HostProperty);
    set => SetValue(HostProperty, value);
  }

  public ReportableNote? Target
  {
    get => (ReportableNote?)GetValue(TargetProperty);
    set => SetValue(TargetProperty, value);
  }

  private DeliveryReport? report;
  private bool presenting;
  private bool attached;

  private static readonly BindableProperty CanReportProperty = BindableProperty.Create(
      "CanReport", typeof(bool), typeof(DeliveryReportButton), false,
      propertyChanged: (source, _, _) => ((DeliveryReportButton)source).UpdateStatus());

  private static readonly BindableProperty SubmittedProperty = BindableProperty.Create(
      "Submitted", typeof(bool), typeof(DeliveryReportButton), false,
      propertyChanged: (source, _, _) => ((DeliveryReportButton)source).UpdateStatus());

  public DeliveryReportButton()
  {
    IsVisible = false;
    HorizontalOptions = LayoutOptions.Start;
    Clicked += OnClicked;
    Loaded += (_, _) => SetAttached(true);
    Unloaded += (_, _) => SetAttached(false);
  }

  internal void SetAttached(bool value)
  {
    if (attached == value) return;
    attached = value;
    if (report is null) return;
    if (attached)
    {
      report.SessionChanged += OnSessionChanged;
      UpdateStatus();
    }
    else report.SessionChanged -= OnSessionChanged;
  }

  private void OnSessionChanged(object? sender, SessionChangedEventArgs args)
  {
    Dispatcher.Dispatch(UpdateStatus);
  }

  private static void Refresh(BindableObject source, object oldValue, object newValue)
  {
    var button = (DeliveryReportButton)source;
    if (button.attached && button.report is not null) button.report.SessionChanged -= button.OnSessionChanged;
    button.report = button.Target is { } target && button.Host is IDeliveryReportHost host
        ? host.Reports.Track(target)
        : null;
    button.RemoveBinding(CanReportProperty);
    button.RemoveBinding(SubmittedProperty);
    if (button.report is { } report)
    {
      if (button.attached) report.SessionChanged += button.OnSessionChanged;
      button.SetBinding(CanReportProperty, Binding.Create(static (DeliveryReport row) => row.CanSubmit, source: report));
      button.SetBinding(SubmittedProperty, Binding.Create(static (DeliveryReport row) => row.Submitted, source: report));
    }
    button.UpdateStatus();
  }

  private void UpdateStatus()
  {
    IsVisible = report?.IsCurrent == true;
    IsEnabled = !presenting && report?.CanSubmit == true;
    UiCopy.Bind(this, TextProperty, report?.Submitted == true
        ? UiMessageKey.NativeSwiftModerationReportsReportSubmitted
        : UiMessageKey.NativeDotnetCsharpDialogsReport);
  }

  private async void OnClicked(object? sender, EventArgs args)
  {
    if (presenting || report is not { CanSubmit: true } original || Target is not { } target ||
        Host is not IDeliveryReportHost { Services: { } services } || Host is not { } page) return;

    bool Current() => original.IsCurrent && report == original && Target == target && Host == page;
    presenting = true;
    UpdateStatus();
    try
    {
      if (!await page.DisplayAlertAsync(
          UiCopy.Localize(UiMessageKey.SharedReportedNoteSentWithReport),
          IsolatedPreview(target.Preview),
          UiCopy.Localize(UiMessageKey.NativeDotnetCsharpDialogsContinue),
          UiCopy.Localize(UiMessageKey.CommonCancel)).ConfigureAwait(true) || !Current()) return;

      await NativeReportPrompt.ShowAsync(
          page,
          UiText.Localized(UiMessageKey.NativeDotnetCsharpDialogsReportUserQuestion),
          services.GetRequiredService<ITurnstileTokenProvider>(),
          (reason, comment, token) => SubmitAsync(
              original, services.GetRequiredService<VouchaApiClient>(), reason, comment, token),
          Current).ConfigureAwait(true);
    }
    finally
    {
      presenting = false;
      UpdateStatus();
    }
  }

  internal static async Task<NativeReportSubmissionResult> SubmitAsync(
      DeliveryReport action, VouchaApiClient client, string reason, string? comment, string token) =>
      await action.SubmitAsync(client, reason, comment, token).ConfigureAwait(true)
          ? NativeReportSubmissionResult.Success
          : NativeReportSubmissionResult.Failure(
              UiText.Localized(action.FailureKey ?? UiMessageKey.NativeSwiftModerationReportsActionFailed), action.RetryAt);

  // Keep untrusted paragraphs separate from the localized system alert title and choices.
  internal static string IsolatedPreview(string preview) =>
      string.Join('\n', preview.ReplaceLineEndings("\n").Split('\n').Select(line => $"\u2068{line}\u2069"));
}
