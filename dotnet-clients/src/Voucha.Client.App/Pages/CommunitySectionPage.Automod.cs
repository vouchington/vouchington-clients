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

  private static Label RecentActionRuleView()
  {
    var rule = new Label { AutomationId = "community-row-automod-action-rule" };
    rule.SetBinding(Label.TextProperty, nameof(CommunitySummaryRow.RecentActionRuleLabel));
    rule.SetBinding(IsVisibleProperty, nameof(CommunitySummaryRow.HasRecentActionRule));
    return rule;
  }

  private VerticalStackLayout HeldAutomodLabelsView() => AutomodLabelsView(
      UiMessageKey.ExtractedCommunitiesCommunityAutomodReviewActionApproveOrRejectItInThe5f8c1d63,
      nameof(CommunitySummaryRow.AwaitsHoldLabel),
      AutomodLabelButton("community-automod-wrong-hold",
          UiMessageKey.ExtractedCommunitiesCommunityAutomodReviewActionWrongHoldB4a2e817,
          (row, ct) => viewModel.LabelHeldAutomodActionAsync(row.Id, wrongHold: true, ct)),
      AutomodLabelButton("community-automod-correct-hold",
          UiMessageKey.ExtractedCommunitiesCommunityAutomodReviewActionCorrectHoldD17f4a09,
          (row, ct) => viewModel.LabelHeldAutomodActionAsync(row.Id, wrongHold: false, ct)));

  private VerticalStackLayout ApprovedAutomodLabelsView() => AutomodLabelsView(
      UiMessageKey.ExtractedCommunitiesCommunityAutomodReviewActionRemoveItFromThePostPage90e2b7d4,
      nameof(CommunitySummaryRow.AwaitsApprovalLabel),
      AutomodLabelButton("community-automod-wrong-approval",
          UiMessageKey.ExtractedCommunitiesCommunityAutomodReviewActionWrongApproval7b34e1a8,
          (row, ct) => viewModel.LabelApprovedAutomodActionAsync(row.Id, wrongApproval: true, ct)),
      AutomodLabelButton("community-automod-correct-approval",
          UiMessageKey.ExtractedCommunitiesCommunityAutomodReviewActionCorrectApprovalE5a90c26,
          (row, ct) => viewModel.LabelApprovedAutomodActionAsync(row.Id, wrongApproval: false, ct)));

  private static VerticalStackLayout AutomodLabelsView(
      UiMessageKey explanationKey, string visibility, Button wrong, Button correct)
  {
    var explanation = UiCopy.Bind(new Label(), Label.TextProperty, explanationKey);
    var labels = new VerticalStackLayout
    {
      Spacing = 3,
      Children = { explanation, new HorizontalStackLayout { Spacing = 8, Children = { wrong, correct } } },
    };
    labels.SetBinding(IsVisibleProperty, visibility);
    return labels;
  }

  private Button AutomodLabelButton(
      string automationId, UiMessageKey key, Func<CommunitySummaryRow, CancellationToken, Task<bool>> label)
  {
    var button = UiCopy.Bind(new Button { AutomationId = automationId }, Button.TextProperty, key);
    button.Clicked += async (_, _) =>
    {
      if (button.BindingContext is CommunitySummaryRow row)
        await InvokeAndRenderAsync(ct => label(row, ct)).ConfigureAwait(true);
    };
    return button;
  }
}
