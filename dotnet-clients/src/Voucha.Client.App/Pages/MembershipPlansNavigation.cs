using System.Diagnostics.CodeAnalysis;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Settings;

namespace Voucha.Client.App.Pages;

internal sealed class MembershipPlansNavigation
{
  private readonly MembershipPlanLoader plans;
  private readonly Page owner;
  private bool navigating;
  private long revision;
  private readonly Button button;
  private readonly Label failure;
  private readonly Func<bool> canView;

  public MembershipPlansNavigation(Page owner, VouchaApiClient client, Button button, Label failure, Func<bool> canView)
  {
    this.owner = owner;
    plans = new MembershipPlanLoader(client.FetchMembershipPlansAsync);
    this.button = button;
    this.failure = failure;
    this.canView = canView;
    button.Clicked += OnClicked;
    owner.Disappearing += (_, _) => Cancel();
    button.PropertyChanged += (_, args) =>
    {
      if (args.PropertyName == nameof(Button.IsVisible) && !button.IsVisible) Cancel();
    };
  }

  private void Cancel()
  {
    revision++;
    failure.IsVisible = false;
    plans.Cancel();
    button.IsEnabled = !navigating;
  }

  [SuppressMessage("Design", "CA1031:Do not catch general exception types",
      Justification = "MAUI click handlers must report request and navigation failures without discarding the current page.")]
  private async void OnClicked(object? sender, EventArgs args)
  {
    if (!canView() || plans.IsLoading || navigating) return;
    var attempt = ++revision;
    button.IsEnabled = false;
    failure.IsVisible = false;
    try
    {
      var catalog = await plans.LoadAsync().ConfigureAwait(true);
      if (attempt != revision || !canView()) return;
      if (catalog is null)
      {
        failure.IsVisible = plans.Failed;
        return;
      }
      var comparison = new MembershipPlanComparison(UiCopy.CurrentLocalization);
      navigating = true;
      try
      {
        await owner.Navigation.PushAsync(new MembershipPlansPage(comparison.Cards(catalog))).ConfigureAwait(true);
      }
      finally { navigating = false; }
    }
    catch (Exception)
    {
      if (attempt == revision) failure.IsVisible = canView();
    }
    finally { button.IsEnabled = !plans.IsLoading && !navigating; }
  }
}
