using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Moderation;
using Voucha.Client.Core.Support;
using Voucha.Client.Core.Topics;

namespace Voucha.Client.App.Pages;

internal sealed class PendingTopicClaimsPage : ContentPage
{
  private readonly PendingTopicClaimsViewModel model;
  private readonly ISessionStore session;
  private readonly VerticalStackLayout list = new() { Padding = 16, Spacing = 12 };
  private CancellationTokenSource? active;

  internal PendingTopicClaimsPage(VouchaApiClient client, ISessionStore session)
  {
    model = new(client, session);
    this.session = session;
    SetDynamicResource(TitleProperty, UiMessageKey.ExtractedIntentsProductOtherTopicClaims105cfd52.Value);
    Content = new ScrollView { Content = list };
  }

  protected override void OnAppearing()
  {
    base.OnAppearing();
    session.SessionChanged += OnSessionChanged;
    _ = PageLoadGuard.RunAsync(LoadMoreAsync);
  }

  protected override void OnDisappearing()
  {
    session.SessionChanged -= OnSessionChanged;
    Clear();
    base.OnDisappearing();
  }

  internal void OnSessionChanged(object? sender, SessionChangedEventArgs args)
  {
    if (!model.Allows(args.Snapshot)) Dispatcher.Dispatch(Clear);
  }

  private void Clear()
  {
    var request = active;
    active = null;
    model.Clear();
    list.Children.Clear();
    request?.Cancel();
  }

  internal async Task LoadMoreAsync()
  {
    if (model.IsLoading) return;
    using var request = new CancellationTokenSource();
    active = request;
    try
    {
      var loading = model.LoadMoreAsync(request.Token);
      Render();
      await loading.ConfigureAwait(true);
      if (active == request) Render();
    }
    finally
    {
      if (active == request) active = null;
    }
  }

  private void Render()
  {
    list.Children.Clear();
    if (!model.IsAuthorized) return;
    foreach (var claim in model.Claims)
    {
      var card = new VerticalStackLayout { Spacing = 4 };
      card.Add(new Label { Text = UiCopy.Resolve(UiText.Verbatim(claim.TopicName)), FontAttributes = FontAttributes.Bold });
      card.Add(new Label
      {
        Text = ModerationLabels.Person(claim.ClaimantDisplayName, claim.ClaimantUsername,
            UiCopy.CurrentLocalization, claim.ClaimantIsDeleted),
      });
      card.Add(new Label { Text = UiCopy.Resolve(UiText.Verbatim(claim.ClaimedRole)) });
      card.Add(new Label { Text = UiCopy.Resolve(UiText.Verbatim(claim.Evidence)) });
      list.Add(new Border { Content = card, Padding = 12 });
    }
    if (model.IsLoading) list.Add(new ActivityIndicator { IsRunning = true });
    else if (model.HasMore)
    {
      var button = UiCopy.Bind(new Button(), Button.TextProperty,
          model.HasError ? UiMessageKey.NativeCommonRetry : UiMessageKey.NativeSwiftCommonLoadMore);
      button.Clicked += (_, _) => _ = PageLoadGuard.RunAsync(LoadMoreAsync);
      list.Add(button);
    }
    else if (model.Claims.Count == 0)
      list.Add(UiCopy.Bind(new Label(), Label.TextProperty, UiMessageKey.NativeSwiftRouteSurfaceNoResults));
  }
}
