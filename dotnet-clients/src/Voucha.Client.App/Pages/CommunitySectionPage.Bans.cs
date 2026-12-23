using Voucha.Client.Core.Communities;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.App.Pages;

public abstract partial class CommunitySectionPage
{
  private Picker? banPicker;
  private Button? liftBanButton;
  private Button? liftAllBansButton;

  // A picker reads its labels only when they are bound, so bind again for "Deleted user" to follow the locale.
  private void RefreshBanPicker()
  {
    if (banPicker is null) return;
    var selected = banPicker.SelectedItem;
    banPicker.ItemDisplayBinding = new Binding(nameof(CommunityBanRow.PickerLabel));
    banPicker.SelectedItem = selected;
    RenderBanLiftActions();
  }

  private void RenderBanLiftActions()
  {
    var canLift = banPicker?.SelectedItem is CommunityBanRow { CanLift: true };
    if (liftBanButton is not null) liftBanButton.IsVisible = canLift;
    if (liftAllBansButton is not null) liftAllBansButton.IsVisible = canLift;
  }

  private View BuildBanRowActions()
  {
    var picker = banPicker = new Picker { ItemDisplayBinding = new Binding(nameof(CommunityBanRow.PickerLabel)) };
    picker.SetBinding(Picker.ItemsSourceProperty, nameof(CommunityDetailViewModel.BanRows));
    var reason = new Label();
    reason.SetBinding(Label.TextProperty, "SelectedBanDetail.Reason");
    var lift = liftBanButton = ActionButton(UiMessageKey.NativeDotnetCsharpCommunitiesLift);
    lift.Clicked += async (_, _) =>
    {
      if (picker.SelectedItem is CommunityBanRow row)
        await InvokeAndRenderAsync(ct => viewModel.LiftBanAsync(row.Id, ct)).ConfigureAwait(true);
    };
    var liftAll = liftAllBansButton = ActionButton(UiMessageKey.ModerationCommunityBansLiftAll);
    liftAll.Clicked += async (_, _) =>
    {
      if (picker.SelectedItem is not CommunityBanRow row) return;
      viewModel.RequestLiftAllBans(row.Id);
      // The ban can run out after it was selected: show that instead of asking to confirm.
      if (!row.CanLift)
      {
        Render();
        return;
      }
      var confirmed = await DisplayAlertAsync(
          UiCopy.Localize(UiMessageKey.ModerationCommunityBansConfirmLiftAll),
          UiCopy.Format(UiMessageKey.ModerationCommunityBansConfirmLiftAllDescription, ("userLabel", row.LiftAllAccountLabel)),
          UiCopy.Localize(UiMessageKey.ModerationCommunityBansLiftAll),
          UiCopy.Localize(UiMessageKey.CommonCancel)).ConfigureAwait(true);
      await InvokeAndRenderAsync(ct => viewModel.ConfirmLiftAllBansAsync(confirmed, ct)).ConfigureAwait(true);
    };
    picker.SelectedIndexChanged += (_, _) => RenderBanLiftActions();
    RenderBanLiftActions();
    return new VerticalStackLayout
    {
      Spacing = 8,
      Children =
      {
        ActionButton(UiMessageKey.NativeDotnetProfileHistory).Also(button => button.Clicked += async (_, _) =>
            await InvokeAndRenderAsync(viewModel.LoadBanHistoryAsync).ConfigureAwait(true)),
        picker,
        ActionButton(UiMessageKey.ModerationCommunityBansActive).Also(button => button.Clicked += async (_, _) =>
        {
          if (picker.SelectedItem is CommunityBanRow row)
            await InvokeAndRenderAsync(ct => viewModel.LoadActiveBansAsync(row.UserId, ct)).ConfigureAwait(true);
        }),
        reason,
        ActionButton(UiMessageKey.NativeDotnetCsharpCommunitiesReason).Also(button => button.Clicked += async (_, _) =>
        {
          if (picker.SelectedItem is CommunityBanRow row)
            await InvokeAndRenderAsync(ct => viewModel.LoadBanDetailAsync(row.Id, ct)).ConfigureAwait(true);
        }),
        lift,
        liftAll,
      },
    };
  }
}
