using System.Diagnostics.CodeAnalysis;
using Voucha.Client.Core.Localization;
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

internal sealed class MembershipPlansPage : ContentPage
{
  private readonly List<(Label Label, MembershipBenefitBullet Benefit)> benefits = [];
  private UiLocaleVersion? localeVersion;

  public MembershipPlansPage(IReadOnlyList<MembershipPlanCard> cards)
  {
    UiCopy.Bind(this, TitleProperty, UiMessageKey.NativeSwiftMembershipMembership);
    var plans = new VerticalStackLayout { Padding = 20, Spacing = 16 };
    foreach (var card in cards)
    {
      var content = new VerticalStackLayout { Spacing = 6 };
      content.Add(UiCopy.Bind(new Label { FontAttributes = FontAttributes.Bold, FontSize = 20 }, Label.TextProperty, card.Name));
      foreach (var benefit in card.Benefits)
      {
        var label = new Label { Text = benefit.Text, LineBreakMode = LineBreakMode.WordWrap };
        benefits.Add((label, benefit));
        content.Add(label);
      }
      plans.Add(content);
    }
    Content = new ScrollView { Content = plans };
  }

  protected override void OnAppearing()
  {
    base.OnAppearing();
    localeVersion = UiCopy.LocaleVersion;
    if (localeVersion is not null) localeVersion.PropertyChanged += OnLocaleChanged;
    RefreshBenefits();
  }

  protected override void OnDisappearing()
  {
    if (localeVersion is not null) localeVersion.PropertyChanged -= OnLocaleChanged;
    base.OnDisappearing();
  }

  private void OnLocaleChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args) => RefreshBenefits();

  private void RefreshBenefits()
  {
    foreach (var (label, benefit) in benefits) label.Text = benefit.Text;
  }
}
