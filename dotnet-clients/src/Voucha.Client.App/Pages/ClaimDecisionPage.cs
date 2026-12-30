using System.Globalization;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Notifications;
using Voucha.Client.Core.Support;

namespace Voucha.Client.App.Pages;

internal sealed class ClaimDecisionPage : ContentPage
{
  private readonly ClaimDecisionViewModel model;
  private readonly ISessionStore session;
  private readonly VerticalStackLayout details = new() { Padding = 16, Spacing = 12 };

  private ClaimDecisionPage(VouchaApiClient client, ISessionStore session, string topicId, string claimId, string title, TimeProvider? clock)
  {
    model = new(client, session, topicId, claimId, clock);
    this.session = session;
    Title = title;
    Content = new ScrollView { Content = details };
  }

  internal static ClaimDecisionPage? ForNotification(
      NotificationRow row, string? path, VouchaApiClient client, ISessionStore session, TimeProvider? clock = null)
  {
    const string prefix = "/topic-claims/";
    if (row.EntityType != "topic_claim" || row.Kind is not ("topic_claim_verified" or "topic_claim_rejected" or "topic_claim_revoked")
        || path is null || !path.StartsWith(prefix, StringComparison.Ordinal)
        || !Guid.TryParseExact(path[prefix.Length..], "D", out _)
        || row.EventKey is not { } key || !key.StartsWith(row.Kind + ":", StringComparison.Ordinal)
        || !Guid.TryParseExact(key[(row.Kind.Length + 1)..], "D", out _)) return null;

    return new(client, session, path[prefix.Length..], key[(row.Kind.Length + 1)..], row.LocalizedTitle, clock);
  }

  protected override void OnAppearing()
  {
    base.OnAppearing();
    session.SessionChanged += OnSessionChanged;
    Clear();
    _ = PageLoadGuard.RunAsync(LoadAsync);
  }

  protected override void OnDisappearing()
  {
    session.SessionChanged -= OnSessionChanged;
    Clear();
    base.OnDisappearing();
  }

  private void OnSessionChanged(object? sender, SessionChangedEventArgs args) =>
      Dispatcher.Dispatch(() =>
      {
        if (!model.IsCurrentViewer) Clear();
      });

  private void Clear()
  {
    model.Clear();
    details.Children.Clear();
  }

  internal async Task LoadAsync()
  {
    if (model.IsLoading) return;
    var spinner = new ActivityIndicator { IsRunning = true };
    details.Children.Clear();
    details.Add(spinner);
    await model.LoadAsync().ConfigureAwait(true);
    if (!details.Children.Contains(spinner)) return;
    details.Children.Clear();
    if (!model.IsCurrentViewer) return;
    if (model.Claim is { } claim)
    {
      if (model.DecisionTitleKey is { } status)
      {
        ClearValue(TitleProperty);
        SetDynamicResource(TitleProperty, status.Value);
      }
      details.Add(new Label { Text = UiCopy.Resolve(UiText.Verbatim(claim.TopicName)), FontAttributes = FontAttributes.Bold });
      details.Add(new Label { Text = UiCopy.Resolve(UiText.Verbatim(claim.ClaimedRole)) });
      var reason = claim.State switch
      {
        "rejected" => claim.RejectionReason,
        "revoked" => claim.RevocationReason,
        _ => null,
      };
      if (!string.IsNullOrEmpty(reason)) details.Add(new Label { Text = UiCopy.Resolve(UiText.Verbatim(reason)) });
    }
    else if (model.CanLoadMore) AddAction(UiMessageKey.NativeSwiftCommonLoadMore);
    else if (model.Error is { } error)
    {
      details.Add(UiCopy.Bind(new Label(), Label.TextProperty, error));
      if (model.FormatRetryTime(UiCopy.CurrentLocalization) is { } retryAt)
      {
        var deadline = new Label { Text = retryAt };
        if (UiCopy.LocaleVersion is { } version)
          deadline.SetBinding(Label.TextProperty, new Binding(nameof(UiLocaleVersion.Version),
              source: version, converter: new RetryTimeConverter(model), mode: BindingMode.OneWay));
        details.Add(deadline);
      }
      AddAction(UiMessageKey.NativeCommonRetry);
    }
    else details.Add(UiCopy.Bind(new Label(), Label.TextProperty, UiMessageKey.NativeSwiftRouteSurfaceNoResults));
  }

  private sealed class RetryTimeConverter(ClaimDecisionViewModel model) : IValueConverter
  {
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        model.FormatRetryTime(UiCopy.CurrentLocalization);

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
  }

  private void AddAction(UiMessageKey key)
  {
    var button = UiCopy.Bind(new Button(), Button.TextProperty, key);
    button.Clicked += (_, _) => _ = PageLoadGuard.RunAsync(LoadAsync);
    details.Add(button);
  }
}
