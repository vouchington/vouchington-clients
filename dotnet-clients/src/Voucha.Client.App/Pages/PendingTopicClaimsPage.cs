using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Moderation;
using Voucha.Client.Core.Support;
using Voucha.Client.Core.Topics;

namespace Voucha.Client.App.Pages;

internal class PendingTopicClaimsPage : ContentPage
{
  private readonly PendingTopicClaimsViewModel model;
  private readonly ISessionStore session;
  private readonly VerticalStackLayout list = new() { Padding = 16, Spacing = 12 };
  private CancellationTokenSource? active;
  private Button? confirmation;
  private bool visible;
  private bool needsReload;
  private readonly List<Button> actions = [];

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
    visible = true;
    needsReload = !model.IsAuthorized;
    session.SessionChanged += OnSessionChanged;
    _ = PageLoadGuard.RunAsync(LoadMoreAsync);
  }

  protected override void OnDisappearing()
  {
    visible = false;
    session.SessionChanged -= OnSessionChanged;
    Clear();
    base.OnDisappearing();
  }

  internal void OnSessionChanged(object? sender, SessionChangedEventArgs args)
  {
    Dispatcher.Dispatch(() =>
    {
      if (!model.Allows(args.Snapshot))
      {
        needsReload = true;
        Clear();
      }
      else if (visible && needsReload && model.IsAuthorized)
      {
        needsReload = false;
        _ = PageLoadGuard.RunAsync(LoadMoreAsync);
      }
    });
  }

  private void Clear()
  {
    var request = active;
    active = null;
    confirmation = null;
    actions.Clear();
    model.Clear();
    list.Children.Clear();
    request?.Cancel();
  }

  internal Task LoadMoreAsync() => RunAsync(model.LoadMoreAsync);

  private async Task RunAsync(Func<CancellationToken, Task> action)
  {
    if (active is not null || model.IsLoading) return;
    using var request = new CancellationTokenSource();
    active = request;
    try
    {
      var loading = action(request.Token);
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
    confirmation = null;
    actions.Clear();
    list.Children.Clear();
    if (!model.IsAuthorized) return;
    var queues = new HorizontalStackLayout { Spacing = 8 };
    queues.Add(QueueButton(UiMessageKey.NativeDotnetResidualPending, false));
    queues.Add(QueueButton(UiMessageKey.SharedProvenanceVerified, true));
    list.Add(queues);
    if (model.DecisionFailed)
      list.Add(UiCopy.Bind(new Label(), Label.TextProperty, UiMessageKey.NativeDotnetCsharpActionFailed));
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
      if (!model.IsLoading)
      {
        if (model.ShowingVerified)
          AddDecision(card, claim, TopicClaimDecision.Revoke, UiMessageKey.NativeDotnetCsharpCommunitiesRevoke);
        else
        {
          AddDecision(card, claim, TopicClaimDecision.Verify, UiMessageKey.ExtractedMfaReauthDialogVerificationPanesVerifyEea2745e);
          AddDecision(card, claim, TopicClaimDecision.Reject, UiMessageKey.NativeSwiftModerationReportsReviewQueueReject);
        }
      }
      list.Add(new Border { Content = card, Padding = 12 });
    }
    if (model.IsLoading) list.Add(new ActivityIndicator { IsRunning = true });
    else if (model.HasMore)
    {
      if (model.LoadError is { } error)
        list.Add(UiCopy.Bind(new Label { AutomationId = "claims-error" }, Label.TextProperty, error));
      var button = UiCopy.Bind(new Button { AutomationId = "claims-more" }, Button.TextProperty,
          model.HasError ? UiMessageKey.NativeCommonRetry : UiMessageKey.NativeSwiftCommonLoadMore);
      button.Clicked += (_, _) => _ = PageLoadGuard.RunAsync(LoadMoreAsync);
      list.Add(button);
    }
    else if (model.Claims.Count == 0)
      list.Add(UiCopy.Bind(new Label(), Label.TextProperty, UiMessageKey.NativeSwiftRouteSurfaceNoResults));
  }

  private Button QueueButton(UiMessageKey label, bool verified)
  {
    var button = UiCopy.Bind(new Button
    {
      AutomationId = verified ? "claims-verified" : "claims-pending",
      IsEnabled = !model.IsLoading && model.ShowingVerified != verified,
    }, Button.TextProperty, label);
    button.Clicked += (_, _) =>
    {
      if (verified != model.ShowingVerified)
        _ = PageLoadGuard.RunAsync(() => RunAsync(model.SwitchQueueAsync));
    };
    return button;
  }

  private void AddDecision(VerticalStackLayout card, TopicClaim claim, TopicClaimDecision decision, UiMessageKey label)
  {
    var button = UiCopy.Bind(new Button { AutomationId = $"claim-{decision}-{claim.Id}" }, Button.TextProperty, label);
    button.Clicked += (_, _) =>
    {
      if (!model.IsAuthorized || !actions.Contains(button) || confirmation is not null) return;
      foreach (var action in actions) action.IsEnabled = false;
      var form = new VerticalStackLayout { Spacing = 8 };
      form.Add(UiCopy.Bind(new Label { FontAttributes = FontAttributes.Bold }, Label.TextProperty, label));
      var confirm = UiCopy.Bind(new Button { AutomationId = "claim-confirm" }, Button.TextProperty,
          UiMessageKey.ExtractedVotesSemanticVoteConfirm);
      confirmation = confirm;
      Editor? reason = null;
      if (decision != TopicClaimDecision.Verify)
      {
        reason = UiCopy.Bind(new Editor { AutomationId = "claim-reason", AutoSize = EditorAutoSizeOption.TextChanges },
            Editor.PlaceholderProperty, UiMessageKey.NativeDotnetCsharpDialogsReason);
        confirm.IsEnabled = false;
        reason.TextChanged += (_, args) => confirm.IsEnabled = !string.IsNullOrWhiteSpace(args.NewTextValue);
        form.Add(reason);
      }
      confirm.Clicked += (_, _) =>
      {
        if (confirmation != confirm || !confirm.IsEnabled) return;
        confirmation = null;
        _ = PageLoadGuard.RunAsync(() => RunAsync(token => model.DecideAsync(claim, decision, reason?.Text, token)));
      };
      var cancel = UiCopy.Bind(new Button { AutomationId = "claim-cancel" }, Button.TextProperty, UiMessageKey.CommonCancel);
      cancel.Clicked += (_, _) => { if (confirmation == confirm) Render(); };
      form.Add(confirm);
      form.Add(cancel);
      card.Add(form);
    };
    actions.Add(button);
    card.Add(button);
  }
}
