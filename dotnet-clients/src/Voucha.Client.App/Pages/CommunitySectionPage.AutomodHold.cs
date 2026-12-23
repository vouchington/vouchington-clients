using Voucha.Client.Core.Communities;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.App.Pages;

public abstract partial class CommunitySectionPage
{
  private static VerticalStackLayout AutomodHoldView()
  {
    var held = new Label { FontAttributes = FontAttributes.Bold, AutomationId = "community-row-automod-hold" };
    held.SetBinding(Label.TextProperty, nameof(CommunitySummaryRow.HeldByAutomodLabel));
    var rule = new Label { AutomationId = "community-row-automod-rule" };
    rule.SetBinding(Label.TextProperty, nameof(CommunitySummaryRow.AutomodRuleLabel));
    rule.SetBinding(IsVisibleProperty, nameof(CommunitySummaryRow.HasAutomodRule));
    var hold = new VerticalStackLayout { Spacing = 3, Children = { held, rule } };
    hold.SetBinding(IsVisibleProperty, nameof(CommunitySummaryRow.HasAutomodHold));
    return hold;
  }

  private VerticalStackLayout HeldAutomodLabelsView()
  {
    var explanation = UiCopy.Bind(new Label(), Label.TextProperty,
        UiMessageKey.ExtractedCommunitiesCommunityAutomodReviewActionApproveOrRejectItInThe5f8c1d63);
    var labels = new VerticalStackLayout
    {
      Spacing = 3,
      Children =
      {
        explanation,
        new HorizontalStackLayout
        {
          Spacing = 8,
          Children =
          {
            HoldLabelButton("community-automod-wrong-hold",
                UiMessageKey.ExtractedCommunitiesCommunityAutomodReviewActionWrongHoldB4a2e817, wrongHold: true),
            HoldLabelButton("community-automod-correct-hold",
                UiMessageKey.ExtractedCommunitiesCommunityAutomodReviewActionCorrectHoldD17f4a09, wrongHold: false),
          },
        },
      },
    };
    labels.SetBinding(IsVisibleProperty, nameof(CommunitySummaryRow.AwaitsHoldLabel));
    return labels;
  }

  private Button HoldLabelButton(string automationId, UiMessageKey key, bool wrongHold)
  {
    var button = UiCopy.Bind(new Button { AutomationId = automationId }, Button.TextProperty, key);
    button.Clicked += async (_, _) =>
    {
      if (button.BindingContext is CommunitySummaryRow { HeldAutomodSourceKey: { } sourceKey })
        await InvokeAndRenderAsync(ct => viewModel.LabelHeldAutomodActionAsync(sourceKey, wrongHold, ct)).ConfigureAwait(true);
    };
    return button;
  }
}
