using Voucha.Client.Core.Api;
using Voucha.Client.Core.Communities;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.App.Pages;

public abstract partial class CommunitySectionPage
{
  private readonly VerticalStackLayout restrictionStatusPanel = new() { Spacing = 8, IsVisible = false };
  private readonly Button activeRestrictionsButton = UiCopy.Bind(
      new Button { AutomationId = "community-restrictions-active" },
      Button.TextProperty,
      UiMessageKey.ModerationRestrictionsActive);
  private readonly Button pastRestrictionsButton = UiCopy.Bind(
      new Button { AutomationId = "community-restrictions-past" },
      Button.TextProperty,
      UiMessageKey.ModerationRestrictionsPast);
  private readonly Label noPastRestrictionsLabel = UiCopy.Bind(
      new Label { AutomationId = "community-restrictions-no-past" },
      Label.TextProperty,
      UiMessageKey.ModerationRestrictionsNoPast);
  private Entry? restrictionIdField;
  private Button? liftRestrictionButton;

  private void InitializeRestrictionStatusPanel()
  {
    activeRestrictionsButton.Clicked += async (_, _) => await InvokeAndRenderAsync(ct =>
        viewModel.SelectRestrictionStatusAsync(CommunityRestrictionStatus.Active, ct)).ConfigureAwait(true);
    pastRestrictionsButton.Clicked += async (_, _) => await InvokeAndRenderAsync(ct =>
        viewModel.SelectRestrictionStatusAsync(CommunityRestrictionStatus.Past, ct)).ConfigureAwait(true);
    restrictionStatusPanel.Children.Add(new HorizontalStackLayout
    {
      Spacing = 6,
      Children = { activeRestrictionsButton, pastRestrictionsButton },
    });
    restrictionStatusPanel.Children.Add(noPastRestrictionsLabel);
  }

  private void RenderRestrictionStatus()
  {
    restrictionStatusPanel.IsVisible = section == CommunityDetailSurfaceSection.Restrictions;
    activeRestrictionsButton.IsEnabled = viewModel.RestrictionStatus != CommunityRestrictionStatus.Active;
    pastRestrictionsButton.IsEnabled = viewModel.RestrictionStatus != CommunityRestrictionStatus.Past;
    noPastRestrictionsLabel.IsVisible = viewModel.ShowsNoPastRestrictions;
    if (restrictionIdField is { } field) field.IsVisible = viewModel.CanLiftRestrictions;
    if (liftRestrictionButton is { } lift) lift.IsVisible = viewModel.CanLiftRestrictions;
  }
}
