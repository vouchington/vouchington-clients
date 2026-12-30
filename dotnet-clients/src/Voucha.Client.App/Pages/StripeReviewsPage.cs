using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.MembershipAdministration;

namespace Voucha.Client.App.Pages;

public sealed class StripeReviewsPage : ContentPage, IUiLocaleChangeListener
{
  private readonly VouchaApiClient api;
  private readonly ISessionStore session;
  private readonly IUiLocalization ui;
  private readonly IUiLocaleController locales;
  private readonly VerticalStackLayout stack = new() { Padding = 16, Spacing = 10 };
  private IDisposable? subscription;
  private StripeReviewsViewModel? model;
  private readonly Entry price = new() { AutomationId = "stripe-price" };
  private readonly Entry currency = new() { AutomationId = "stripe-currency" };
  private readonly Entry amount = new() { AutomationId = "stripe-amount", Keyboard = Keyboard.Numeric };
  private readonly Entry start = new() { AutomationId = "stripe-start" };
  private readonly Entry end = new() { AutomationId = "stripe-end" };

  public StripeReviewsPage(VouchaApiClient api, ISessionStore session, IUiLocalization ui, IUiLocaleController locales)
  {
    this.api = api;
    this.session = session;
    this.ui = ui;
    this.locales = locales;
    Content = new ScrollView { Content = stack };
  }

  internal static Button EntryButton(ISessionStore session, Func<Task> open)
  {
    var reviews = UiCopy.Bind(new Button { AutomationId = "stripe-reviews" }, Button.TextProperty,
        UiMessageKey.SharedMembershipStripeReviewTitle);
    reviews.Clicked += async (_, _) =>
    {
      if (!StripeReviewsViewModel.CanReview(session.Current) || !reviews.IsEnabled) return;
      reviews.IsEnabled = false;
      try { await open().ConfigureAwait(true); }
      finally { reviews.IsEnabled = true; }
    };
    return reviews;
  }

  protected override void OnAppearing()
  {
    base.OnAppearing();
    session.SessionChanged += OnSessionChanged;
    subscription = locales.SubscribeLocaleChanges(this);
    model = new StripeReviewsViewModel(api, session);
    _ = RunAsync(model, model.LoadAsync());
  }

  protected override void OnDisappearing()
  {
    session.SessionChanged -= OnSessionChanged;
    subscription?.Dispose();
    Clear();
    base.OnDisappearing();
  }

  private void OnSessionChanged(object? sender, SessionChangedEventArgs args) =>
      Dispatcher.Dispatch(() => { if (model is { Current: false }) Clear(); });

  private void Clear()
  {
    model?.Invalidate();
    model = null;
    Render();
  }

  public void OnUiLocaleChanged() => Render();

  private async Task RunAsync(StripeReviewsViewModel owner, Task operation)
  {
    Render();
    await operation.ConfigureAwait(true);
    if (model == owner) Render();
  }

  private void Render()
  {
    Title = ui.Localize(UiMessageKey.SharedMembershipStripeReviewTitle);
    stack.Children.Clear();
    if (model?.Detail is null) price.Text = currency.Text = amount.Text = start.Text = end.Text = string.Empty;
    if (model is not { Current: true } current) return;
    stack.IsEnabled = !current.Busy;
    if (current.Busy) stack.Add(new ActivityIndicator { IsRunning = true });
    if (current.Notice is { } notice) stack.Add(new Label { Text = ui.Localize(notice) });
    if (current.Detail is { } detail)
    {
      RenderDetail(current, detail);
      return;
    }
    AddButton(UiText.Localized(UiMessageKey.NativeDotnetCommonRefresh), () => _ = RunAsync(current, current.LoadAsync()));
    if (current.Rows.Count == 0 && current.After is null && !current.Busy && current.Notice is null)
      stack.Add(new Label { Text = ui.Localize(UiMessageKey.SharedMembershipStripeReviewEmpty) });
    foreach (var row in current.Rows)
      AddButton(Invoice(row), () => _ = RunAsync(current, current.SelectAsync(row)));
    if (current.After is not null)
      AddButton(UiText.Localized(UiMessageKey.NativeSwiftCommonLoadMore), () => _ = RunAsync(current, current.LoadAsync(more: true)));
  }

  private static UiText Invoice(StripePurchaseReview row) =>
      UiText.Localized(UiMessageKey.SharedMembershipStripeReviewInvoice, ("id", row.OriginatingInvoiceId));

  private void RenderDetail(StripeReviewsViewModel current, StripePurchaseReview row)
  {
    stack.Add(new Label { Text = ui.Resolve(Invoice(row)) });
    stack.Add(new Label { Text = ui.Format(UiMessageKey.SharedMembershipStripeReviewCollision,
        ("date", ui.FormatDateTime(row.CollisionAt, TimeZoneInfo.Local))) });
    stack.Add(new Label { Text = ui.Format(row.WinningSourceKind == "family"
        ? UiMessageKey.SharedMembershipStripeReviewFamily : UiMessageKey.SharedMembershipStripeReviewDirect,
        ("plan", ui.Localize(row.WinningPlan == "plus" ? UiMessageKey.NativeSwiftMembershipPlus : UiMessageKey.NativeSwiftMembershipPro))) });
    stack.Add(new Label { Text = ui.Format(UiMessageKey.SharedMembershipStripeReviewLines,
        ("mapped", ui.FormatNumber(row.MappedMembershipLineCount)), ("total", ui.FormatNumber(row.InvoiceLineCount))) });
    if (current.Decision != UiMessageKey.SharedMembershipStripeReviewDismiss)
    {
      Field(UiMessageKey.SharedMembershipStripeReviewPrice, price);
      Field(UiMessageKey.SharedMembershipStripeReviewAmount, amount);
      Field(UiMessageKey.SharedMembershipStripeReviewCurrency, currency);
      Field(UiMessageKey.SharedMembershipStripeReviewStart, start);
      Field(UiMessageKey.SharedMembershipStripeReviewEnd, end);
    }
    if (current.Decision is { } decision)
    {
      stack.Add(new Label { Text = ui.Localize(UiMessageKey.SharedMembershipStripeReviewReview) });
      AddButton(UiText.Localized(decision), () => _ = RunAsync(current, current.ConfirmAsync()));
    }
    else
    {
      AddButton(UiText.Localized(UiMessageKey.SharedMembershipStripeReviewCreate), () =>
      {
        current.PrepareReversal(new(price.Text ?? "", currency.Text ?? "", amount.Text ?? "", start.Text ?? "", end.Text ?? ""));
        Render();
      });
      AddButton(UiText.Localized(UiMessageKey.SharedMembershipStripeReviewDismiss), () => { current.PrepareDismissal(); Render(); });
    }
    AddButton(UiText.Localized(UiMessageKey.CommonCancel), () => { current.Cancel(); Render(); });
  }

  private void Field(UiMessageKey key, Entry input)
  {
    var caption = ui.Localize(key);
    stack.Add(new Label { Text = caption });
    SemanticProperties.SetDescription(input, caption);
    input.IsReadOnly = model?.Decision is not null;
    stack.Add(input);
  }

  private void AddButton(UiText title, Action action)
  {
    var button = new Button { Text = ui.Resolve(title), MinimumHeightRequest = 44 };
    button.Clicked += (_, _) => action();
    stack.Add(button);
  }
}
