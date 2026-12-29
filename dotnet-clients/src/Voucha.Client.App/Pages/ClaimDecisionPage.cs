using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Notifications;
using Voucha.Client.Core.Support;

namespace Voucha.Client.App.Pages;

internal sealed class ClaimDecisionPage : ContentPage
{
  private readonly VouchaApiClient client;
  private readonly ISessionStore session;
  private readonly string? viewer;
  private readonly string topicId;
  private readonly string claimId;
  private readonly VerticalStackLayout details = new() { Padding = 16, Spacing = 12 };
  private string? after;
  private CancellationTokenSource? active;

  private ClaimDecisionPage(VouchaApiClient client, ISessionStore session, string topicId, string claimId, string title)
  {
    this.client = client;
    this.session = session;
    viewer = session.Current.Identity?.Id;
    this.topicId = topicId;
    this.claimId = claimId;
    Title = title;
    Content = new ScrollView { Content = details };
  }

  internal static ClaimDecisionPage? ForNotification(
      NotificationRow row, string? path, VouchaApiClient client, ISessionStore session)
  {
    const string prefix = "/topic-claims/";
    if (row.EntityType != "topic_claim" || row.Kind is not ("topic_claim_verified" or "topic_claim_rejected" or "topic_claim_revoked")
        || path is null || !path.StartsWith(prefix, StringComparison.Ordinal)
        || !Guid.TryParseExact(path[prefix.Length..], "D", out _)
        || row.EventKey is not { } key || !key.StartsWith(row.Kind + ":", StringComparison.Ordinal)
        || !Guid.TryParseExact(key[(row.Kind.Length + 1)..], "D", out _)) return null;

    return new(client, session, path[prefix.Length..], key[(row.Kind.Length + 1)..], row.LocalizedTitle);
  }

  protected override void OnAppearing()
  {
    base.OnAppearing();
    session.SessionChanged += OnSessionChanged;
    after = null;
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
        if (viewer != session.Current.Identity?.Id) Clear();
      });

  private void Clear()
  {
    var previous = active;
    active = null;
    previous?.Cancel();
    details.Children.Clear();
  }

  internal async Task LoadAsync()
  {
    if (active is not null || viewer is null || viewer != session.Current.Identity?.Id) return;
    using var request = new CancellationTokenSource();
    active = request;
    details.Children.Clear();
    details.Add(new ActivityIndicator { IsRunning = true });
    try
    {
      var page = await client.FetchTopicClaimsAsync(topicId, mineOnly: true, after: after,
          cancellationToken: request.Token).ConfigureAwait(true);
      if (active != request || viewer != session.Current.Identity?.Id) return;
      details.Children.Clear();
      var claim = page.Results.FirstOrDefault(item => item.TopicId == topicId && item.Id == claimId);
      if (claim is not null)
      {
        details.Add(new Label { Text = claim.TopicName, FontAttributes = FontAttributes.Bold });
        details.Add(new Label { Text = claim.ClaimedRole });
        var reason = claim.State switch
        {
          "rejected" => claim.RejectionReason,
          "revoked" => claim.RevocationReason,
          _ => null,
        };
        if (!string.IsNullOrEmpty(reason)) details.Add(new Label { Text = reason });
      }
      else if (page.PageInfo.HasNextPage && page.PageInfo.EndCursor is { Length: > 0 } cursor && cursor != after)
      {
        after = cursor;
        AddAction(UiMessageKey.NativeSwiftCommonLoadMore);
      }
      else
      {
        details.Add(UiCopy.Bind(new Label(), Label.TextProperty, UiMessageKey.NativeSwiftRouteSurfaceNoResults));
      }
    }
    catch (Exception error) when (error is HttpRequestException or OperationCanceledException)
    {
      if (active != request || viewer != session.Current.Identity?.Id) return;
      details.Children.Clear();
      AddAction(UiMessageKey.NativeCommonRetry);
    }
    finally
    {
      if (active == request) active = null;
    }
  }

  private void AddAction(UiMessageKey key)
  {
    var button = UiCopy.Bind(new Button(), Button.TextProperty, key);
    button.Clicked += (_, _) => _ = PageLoadGuard.RunAsync(LoadAsync);
    details.Add(button);
  }
}
