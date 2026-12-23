using Voucha.Client.Core.Communities;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.App.Pages;

public abstract partial class CommunitySectionPage
{
  private View BuildModerationActions()
  {
    var selection = new Picker
    {
      AutomationId = "community-moderation-target",
      ItemDisplayBinding = new Binding(nameof(CommunityModerationRow.Title)),
    };
    selection.SetBinding(Picker.ItemsSourceProperty, nameof(CommunityDetailViewModel.ModerationActionRows));
    selection.SetDynamicResource(Picker.TitleProperty, UiMessageKey.NativeDotnetCsharpCommunitiesModerationResults.Value);
    // No Entry.MaxLength: it cuts a paste without saying so. Keep the text and hold back the actions that send it.
    var reason = TextField(UiMessageKey.NativeDotnetCsharpCommunitiesReason);
    reason.AutomationId = "community-moderation-reason";
    var reportStatus = LocalizedPicker(UiMessageKey.NativeDotnetModerationRebasedReviewed,
        UiMessageKey.NativeSwiftModerationReportsDismissed);
    reportStatus.AutomationId = "community-report-resolution-status";
    reportStatus.SelectedIndex = 0;
    var postStatus = LocalizedPicker(UiMessageKey.NativeDotnetModerationApproved,
        UiMessageKey.NativeDotnetModerationRejected);
    postStatus.AutomationId = "community-post-review-status";
    postStatus.SelectedIndex = 0;
    var reasonCount = new Label { AutomationId = "community-moderation-reason-count", IsVisible = false };
    void CountReason()
    {
      reasonCount.IsVisible = !CommunityDetailViewModel.FitsModerationReason(reason.Text);
      if (reasonCount.IsVisible)
        reasonCount.Text = UiCopy.Format(UiMessageKey.NativeDotnetSettingsCharacterCount,
            ("count", reason.Text!.Trim().Length));
    }
    reason.TextChanged += (_, _) => CountReason();
    var destination = new Label { AutomationId = "community-moderation-destination", IsVisible = false };
    selection.SelectedIndexChanged += (_, _) =>
    {
      destination.Text = (selection.SelectedItem as CommunityModerationRow)?.LinkDestination;
      destination.IsVisible = destination.Text is not null;
    };
    var actions = new VerticalStackLayout { Spacing = 8, Children = { selection, destination, reason, reasonCount, reportStatus, postStatus } };
    void Add(UiMessageKey key, Func<CommunityModerationRow, bool> enabled,
        Func<CommunityModerationRow, CancellationToken, Task> action, Func<bool>? sendsReason = null)
    {
      var button = ActionButton(key);
      button.IsEnabled = false;
      void Refresh() => button.IsEnabled = selection.SelectedItem is CommunityModerationRow row && enabled(row) &&
          (sendsReason?.Invoke() != true || CommunityDetailViewModel.FitsModerationReason(reason.Text));
      selection.SelectedIndexChanged += (_, _) => Refresh();
      reason.TextChanged += (_, _) => Refresh();
      postStatus.SelectedIndexChanged += (_, _) => Refresh();
      button.Clicked += async (_, _) =>
      {
        if (selection.SelectedItem is CommunityModerationRow row && enabled(row))
          await InvokeAndRenderAsync(ct => action(row, ct)).ConfigureAwait(true);
      };
      actions.Children.Add(button);
    }
    Add(UiMessageKey.NativeDotnetCsharpCommunitiesModerationResults, row => row.PostId is not null,
        async (row, ct) => { await viewModel.LoadModerationResultsAsync(row.PostId!, ct).ConfigureAwait(true); });
    Add(UiMessageKey.NativeDotnetCsharpCommunitiesWarn, row => row.UserId is not null,
        async (row, ct) => { await viewModel.IssueWarningAsync(row.UserId!, reason.Text ?? string.Empty,
            reportId: row.ReportId, cancellationToken: ct).ConfigureAwait(true); },
        () => true);
    Add(UiMessageKey.NativeDotnetCsharpCommunitiesReviewPost,
        row => row.PostId is not null && (postStatus.SelectedIndex == 1 || row.ReviewVersion is not null),
        async (row, ct) => { await (postStatus.SelectedIndex == 1
            ? viewModel.RejectPostAsync(row.PostId!, OptionalText(reason), ct)
            : viewModel.ApprovePostAsync(row.PostId!, row.ReviewVersion, ct)).ConfigureAwait(true); },
        () => postStatus.SelectedIndex == 1);
    Add(UiMessageKey.NativeDotnetCsharpCommunitiesResolveReport, row => row.ReportId is not null,
        async (row, ct) => { await viewModel.ResolveModerationReportAsync(row.ReportId!, reportStatus.SelectedIndex == 1 ? "dismissed" : "reviewed", ct).ConfigureAwait(true); });
    Add(UiMessageKey.NativeDotnetCsharpCommunitiesConfirmEvasion, row => row.UserId is not null && row.HasBanEvasion,
        async (row, ct) => { await viewModel.ConfirmBanEvasionAsync(row.UserId!, ct).ConfigureAwait(true); });
    Add(UiMessageKey.NativeDotnetCsharpCommunitiesDismissEvasion, row => row.UserId is not null && row.HasBanEvasion,
        async (row, ct) => { await viewModel.DismissBanEvasionAsync(row.UserId!, ct).ConfigureAwait(true); });
    var recent = ActionButton(UiMessageKey.NativeDotnetCsharpCommunitiesRecentActions);
    recent.Clicked += async (_, _) => await InvokeAndRenderAsync(ct =>
        viewModel.LoadAutomodRecentActionsAsync(cancellationToken: ct)).ConfigureAwait(true);
    actions.Children.Add(recent);
    return actions;
  }
}
