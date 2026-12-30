using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.MembershipAdministration;
using Voucha.Client.Core.Support;

namespace Voucha.Client.App.Pages;

internal sealed class MembershipRefundPanel(
    MembershipGrantViewModel grants, IUiLocalization localization, VouchaApiClient client, ISessionStore session)
    : VerticalStackLayout
{
  private readonly MembershipRefundReview review = new(client, session);
  private static readonly (string Value, UiMessageKey Key)[] Reasons =
  [
    ("refunded_outside_app", UiMessageKey.SharedMembershipRefundOutside),
    ("lost_dispute", UiMessageKey.SharedMembershipRefundDispute),
    ("paid_by_other_means", UiMessageKey.SharedMembershipRefundOther),
  ];
  private bool active;
  private int version;
  private Task? latest;

  internal void Start()
  {
    if (active) return;
    active = true;
    session.SessionChanged += SessionChanged;
    Select();
  }

  internal void Stop()
  {
    active = false;
    session.SessionChanged -= SessionChanged;
    review.Clear();
    Render();
  }

  private void SessionChanged(object? sender, SessionChangedEventArgs args) => Dispatcher.Dispatch(() =>
  {
    if (!active) return;
    if (!review.Allows(args.Snapshot) || !review.Authorized) review.Clear();
    Select();
  });

  internal void Select()
  {
    if (!active || !review.Authorized || grants.SelectedUser is not { } user)
    {
      review.Clear();
      Render();
      return;
    }
    if (user.Id != review.UserId) Run(review.LoadAsync(user.Id));
  }

  private void Run(Task work)
  {
    latest = work;
    Render();
    if (work.IsCompletedSuccessfully) return;
    _ = PageLoadGuard.RunAsync(async () =>
    {
      await work.ConfigureAwait(true);
      if (latest == work && active) Render();
    });
  }

  private string Text(UiMessageKey key) => localization.Localize(key);

  internal void Render()
  {
    version++;
    Children.Clear();
    IsVisible = active && review.Authorized && review.UserId is not null && grants.SelectedUser?.Id == review.UserId;
    if (!IsVisible) return;
    Add(new Label { Text = Text(UiMessageKey.ExtractedAdminMembershipRefundPanelMembershipRefunds9b8009ac), FontAttributes = FontAttributes.Bold });
    if (review.Busy)
    {
      Add(new ActivityIndicator { IsRunning = true });
      return;
    }
    if (review.Message is { } message)
    {
      var text = review.Refusal is { } refusal ? localization.Resolve(UiText.Verbatim(refusal)) : Text(message);
      Add(new Label { Text = text, AutomationId = "refund-message" });
    }
    else if (review.Operations.Count == 0) Add(new Label { Text = Text(UiMessageKey.NativeSwiftRouteSurfaceNoResults) });
    foreach (var operation in review.Operations) ShowOperation(operation);
    Add(ActionButton("refund-refresh", review.Message == UiMessageKey.ExtractedAdminMembershipRefundPanelChargesUnavailable
        ? UiMessageKey.ExtractedAdminMembershipRefundPanelRetry : UiMessageKey.NativeDotnetCommonRefresh,
        () => Run(review.LoadAsync(review.UserId!))));
  }

  private Button ActionButton(string id, UiMessageKey label, Action clicked)
  {
    var current = version;
    var button = new Button { Text = Text(label), AutomationId = id };
    button.Clicked += (_, _) =>
    {
      if (active && current == version && review.Authorized && review.UserId == grants.SelectedUser?.Id && !review.Busy)
        clicked();
    };
    return button;
  }

  private void ShowOperation(MembershipRefundOperation operation)
  {
    var amount = operation.Amount;
    var display = Currency.MinorUnitExponentFor(amount.Currency) is { } exponent
        ? localization.FormatCurrency(amount.ToMajorUnits(exponent), amount.Currency, exponent, exponent)
        : localization.Localize(UiMessageKey.NativeSwiftMembershipPriceUnavailable);
    var box = new VerticalStackLayout { Spacing = 6 };
    box.Add(new Label { Text = localization.Resolve(UiText.Verbatim(operation.Id)) });
    box.Add(new Label { Text = display });
    box.Add(new Label { Text = localization.FormatDateTime(operation.RequestedAt, TimeZoneInfo.Local) });
    box.Add(new Label { Text = Text(operation.Stopped ? UiMessageKey.SharedMembershipRefundStopped : UiMessageKey.SharedMembershipRefundOpen) });
    if (operation.CancellationPending)
      box.Add(new Label { Text = Text(UiMessageKey.SharedMembershipRefundDrop), FontAttributes = FontAttributes.Bold });
    box.Add(new Label { Text = Text(UiMessageKey.SharedMembershipRefundResolution) });
    var reason = new Picker
    {
      AutomationId = "refund-reason", Title = Text(UiMessageKey.SharedMembershipRefundChoose),
      ItemsSource = Reasons.Select(item => Text(item.Key)).ToArray(),
    };
    var choice = new VerticalStackLayout { Spacing = 6 };
    var next = ActionButton("refund-review", UiMessageKey.NativeDotnetCsharpDialogsContinue, () =>
    {
      if (reason.SelectedIndex < 0 || reason.SelectedIndex >= Reasons.Length) return;
      var selected = Reasons[reason.SelectedIndex];
      version++;
      Children.Clear();
      box.Children.Remove(choice);
      box.Add(new Label { Text = Text(selected.Key) });
      box.Add(ActionButton("refund-confirm", UiMessageKey.SharedMembershipRefundClose,
          () => Run(review.CloseAsync(operation, selected.Value))));
      box.Add(ActionButton("refund-cancel", UiMessageKey.CommonCancel, Render));
      Add(box);
    });
    next.IsEnabled = false;
    reason.SelectedIndexChanged += (_, _) => next.IsEnabled = reason.SelectedIndex >= 0;
    choice.Add(reason);
    choice.Add(next);
    box.Add(choice);
    Add(box);
  }
}
