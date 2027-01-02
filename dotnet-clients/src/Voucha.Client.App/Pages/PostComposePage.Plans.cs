using System.Diagnostics.CodeAnalysis;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Settings;

namespace Voucha.Client.App.Pages;

public partial class PostComposePage
{
  [SuppressMessage("Design", "CA1031:Do not catch general exception types",
      Justification = "MAUI click handlers must report request and navigation failures without discarding the draft.")]
  private async void OnViewPlansClicked(object? sender, EventArgs args)
  {
    if (!viewModel.CanViewPlans || plans.IsLoading || comparingPlans || isPublishingInProgress) return;
    viewModel.DraftAccountChanged += OnComparisonAccountChanged;
    try
    {
      var loading = plans.LoadAsync();
      RenderPlanState();
      var catalog = await loading.ConfigureAwait(true);
      if (catalog is null || !viewModel.CanViewPlans) return;
      var comparison = new MembershipPlanComparison(UiCopy.CurrentLocalization);
      var page = new MembershipPlansPage(comparison.Cards(catalog));
      comparingPlans = true;
      await Navigation.PushAsync(page).ConfigureAwait(true);
    }
    catch (Exception)
    {
      FinishComparison();
      PlansFailure.IsVisible = viewModel.CanViewPlans;
    }
    finally
    {
      if (!comparingPlans && !plans.IsLoading) FinishComparison();
      ViewPlansButton.IsEnabled = !plans.IsLoading;
      if (plans.Failed) PlansFailure.IsVisible = viewModel.CanViewPlans;
    }
  }

  private void RenderPlanState()
  {
    ViewPlansButton.IsEnabled = !plans.IsLoading;
    PlansFailure.IsVisible = plans.Failed && viewModel.CanViewPlans;
  }

  private void CancelPlans()
  {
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
    plans.Cancel();
    RenderPlanState();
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
