using Voucha.Client.Core.Communities;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.App.Pages;

public abstract partial class CommunitySectionPage
{
  /// <summary>The history row a reinstate was pressed on, until that row has taken focus back.</summary>
  private string? modlogFocusRowId;

  private View ModlogRowTemplate()
  {
    var row = new VerticalStackLayout { Spacing = 3 };
    row.BindingContextChanged += (_, _) => RenderModlogRow(row);
    return row;
  }

  private void RenderModlogRow(VerticalStackLayout view)
  {
    view.Children.Clear();
    if (view.BindingContext is not CommunitySummaryRow row) return;
    var action = new Label { Text = row.Title, FontAttributes = FontAttributes.Bold };
    view.Children.Add(action);
    view.Children.Add(new Label { Text = row.Subtitle });
    view.Children.Add(new Label { Text = row.Detail });
    if (modlogFocusRowId == row.Id)
    {
      action.Loaded += (_, _) => action.SetSemanticFocus();
      if (viewModel.ModlogReinstate.SendingRowId is null) modlogFocusRowId = null;
    }
    if (row.Modlog is not { } details) return;
    if (details.TitleText is { } title) view.Children.Add(ModlogPostTitle(title, details));
    if (details.RuleText is { } rule)
    {
      view.Children.Add(new Label { Text = UiCopy.Resolve(rule), AutomationId = "community-modlog-rule" });
    }
    if (details.ReinstateSourceKey is not null) view.Children.Add(ModlogReinstateButton(row.Id));
    if (viewModel.ModlogReinstate.ResultRowId == row.Id && viewModel.ModlogReinstate.Result is { } result)
    {
      view.Children.Add(new Label { Text = UiCopy.Resolve(result), AutomationId = "community-modlog-result" });
      if (viewModel.ModlogReinstate.ReturnedToQueue) AddReturnedToQueueActions(view);
    }
  }

  private void AddReturnedToQueueActions(VerticalStackLayout view)
  {
    view.Children.Add(UiCopy.Bind(
        new Label { AutomationId = "community-modlog-approve-to-publish" },
        Label.TextProperty,
        UiMessageKey.ModerationReinstateApproveToPublish));
    var open = LinkButton(
        UiCopy.Localize(UiMessageKey.ModerationReinstateOpenQueue),
        $"/communities/{Uri.EscapeDataString(Slug ?? string.Empty)}/settings/moderation");
    open.AutomationId = "community-modlog-open-queue";
    view.Children.Add(open);
  }

  private View ModlogPostTitle(UiText title, CommunityModlogDetails details)
  {
    var text = UiCopy.Resolve(title);
    View view = details.LinkPath is { } path
        ? LinkButton(text, path)
        : new Label { Text = text };
    view.AutomationId = "community-modlog-post";
    if (details.TitleFlowDirection is { } direction)
      view.FlowDirection = direction == "RightToLeft" ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
    return view;
  }

  private Button ModlogReinstateButton(string rowId)
  {
    var button = UiCopy.Bind(
        new Button { AutomationId = "community-modlog-reinstate", HorizontalOptions = LayoutOptions.Start },
        Button.TextProperty,
        UiMessageKey.ExtractedCommunitiesCommunityAutomodReviewActionReinstate67cbd550);
    button.IsEnabled = viewModel.ModlogReinstate.SendingRowId is null;
    button.Clicked += async (_, _) =>
    {
      modlogFocusRowId = rowId;
      await InvokeAndRenderAsync(ct => viewModel.ReinstateModlogPostAsync(rowId, ct)).ConfigureAwait(true);
    };
    return button;
  }
}
