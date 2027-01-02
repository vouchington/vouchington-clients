using System.Diagnostics.CodeAnalysis;
using Voucha.Client.Core.Settings;

namespace Voucha.Client.App.Pages;

public partial class PostComposePage
{
  private long plansAttempt;

  private async void OnViewPlansClicked(object? sender, EventArgs args) =>
      await ComparePlansAsync(page => Navigation.PushAsync(page)).ConfigureAwait(true);

  [SuppressMessage("Design", "CA1031:Do not catch general exception types",
      Justification = "MAUI click handlers must report request and navigation failures without discarding the draft.")]
  internal async Task ComparePlansAsync(Func<Page, Task> navigate)
  {
    if (!viewModel.CanViewPlans || plans.IsLoading || comparingPlans || isPublishingInProgress) return;
    var attempt = ++plansAttempt;
    viewModel.DraftAccountChanged += OnComparisonAccountChanged;
    var navigationFailed = false;
    try
    {
      var loading = plans.LoadAsync();
      RenderPlanState();
      var catalog = await loading.ConfigureAwait(true);
      if (attempt != plansAttempt || catalog is null || !viewModel.CanViewPlans) return;
      var comparison = new MembershipPlanComparison(UiCopy.CurrentLocalization);
      var page = new MembershipPlansPage(comparison.Cards(catalog));
      comparingPlans = true;
      await navigate(page).ConfigureAwait(true);
    }
    catch (Exception)
    {
      if (attempt != plansAttempt) return;
      FinishComparison();
      navigationFailed = true;
    }
    finally
    {
      if (attempt == plansAttempt)
      {
        if (!comparingPlans) FinishComparison();
        RenderPlanState(navigationFailed);
      }
    }
  }

  private void RenderPlanState(bool navigationFailed = false)
  {
    ViewPlansButton.IsEnabled = !plans.IsLoading;
    PlansFailure.IsVisible = (plans.Failed || navigationFailed) && viewModel.CanViewPlans;
  }

  private void CancelPlans()
  {
    plansAttempt++;
    FinishComparison();
    plans.Cancel();
    RenderPlanState();
  }

  private void FinishComparison()
  {
    comparingPlans = false;
    viewModel.DraftAccountChanged -= OnComparisonAccountChanged;
  }

  private void OnComparisonAccountChanged(object? sender, EventArgs args)
  {
    if (!comparingPlans) CancelPlans();
    imageSelectionBatchCancellationSource?.Cancel();
    viewModel.ResetDraft();
  }
}
