using Voucha.Client.Core.Api;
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
    var reasonCount = CountedReason(reason, "community-moderation-reason-count");
    // Staff text is kept from the author. It has its own box because the reason box also sends warnings, which the author reads.
    var privateNote = TextField(UiMessageKey.ExtractedModerationStaffPrivateNotePrivateNoteTheAuthorDoesNotC5d20bca);
    privateNote.AutomationId = "community-moderation-private-note";
    var privateNoteCount = CountedReason(privateNote, "community-moderation-private-note-count");
    var disclosure = new Label { AutomationId = "community-moderation-author-sees-reason" };
    disclosure.SetDynamicResource(Label.TextProperty, UiMessageKey.ModerationRejectPostAuthorSeesReason.Value);
    // The box on screen is the one the person typed in, so it decides which field the text is sent as.
    Entry RejectionText() => privateNote.IsVisible ? privateNote : reason;
    CommunityPostRejection Rejection(CommunityModerationRow row) => privateNote.IsVisible
        ? CommunityPostRejection.StaffNote(privateNote.Text)
        : CommunityPostRejection.ModeratorReason(reason.Text, row.ReviewVersion!);
    void UpdateRejectionFields()
    {
      var row = selection.SelectedItem as CommunityModerationRow;
      var rejectingPost = postStatus.SelectedIndex == 1 && row?.PostId is not null;
      privateNote.IsVisible = rejectingPost && IsStaffViewer();
      disclosure.IsVisible = rejectingPost && !privateNote.IsVisible &&
          row is { AuthorSeesRejectionReason: true, ReviewVersion: not null };
      privateNoteCount.IsVisible = privateNote.IsVisible && !CommunityDetailViewModel.FitsModerationReason(privateNote.Text);
    }
    UpdateRejectionFields();
    selection.SelectedIndexChanged += (_, _) => UpdateRejectionFields();
    postStatus.SelectedIndexChanged += (_, _) => UpdateRejectionFields();
    var destination = new Label { AutomationId = "community-moderation-destination", IsVisible = false };
    selection.SelectedIndexChanged += (_, _) =>
    {
      destination.Text = (selection.SelectedItem as CommunityModerationRow)?.LinkDestination;
      destination.IsVisible = destination.Text is not null;
    };
    var actions = new VerticalStackLayout { Spacing = 8, Children = { selection, destination, reason, disclosure, reasonCount, privateNote, privateNoteCount, reportStatus, postStatus } };
    void Add(UiMessageKey key, Func<CommunityModerationRow, bool> enabled,
        Func<CommunityModerationRow, CancellationToken, Task> action, Func<Entry?>? sends = null)
    {
      var button = ActionButton(key);
      button.IsEnabled = false;
      void Refresh() => button.IsEnabled = selection.SelectedItem is CommunityModerationRow row && enabled(row) &&
          (sends?.Invoke() is not { } box || CommunityDetailViewModel.FitsModerationReason(box.Text));
      selection.SelectedIndexChanged += (_, _) => Refresh();
      reason.TextChanged += (_, _) => Refresh();
      privateNote.TextChanged += (_, _) => Refresh();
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
    Add(UiMessageKey.NativeDotnetCsharpCommunitiesWarn, row => row.WarningTarget is not null,
        async (row, ct) => { await viewModel.IssueWarningAsync(row.WarningTarget!, reason.Text ?? string.Empty,
            cancellationToken: ct).ConfigureAwait(true); },
        () => reason);
    Add(UiMessageKey.NativeDotnetCsharpCommunitiesReviewPost,
        row => row.PostId is not null && (privateNote.IsVisible || row.ReviewVersion is not null),
        async (row, ct) => { await (postStatus.SelectedIndex == 1
            ? viewModel.RejectPostAsync(row.PostId!, Rejection(row), ct)
            : viewModel.ApprovePostAsync(row.PostId!, row.ReviewVersion, ct)).ConfigureAwait(true); },
        () => postStatus.SelectedIndex == 1 ? RejectionText() : null);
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

  private static Label CountedReason(Entry entry, string automationId)
  {
    var count = new Label { AutomationId = automationId, IsVisible = false };
    entry.TextChanged += (_, _) =>
    {
      count.IsVisible = !CommunityDetailViewModel.FitsModerationReason(entry.Text);
      if (count.IsVisible)
        count.Text = UiCopy.Format(UiMessageKey.NativeDotnetSettingsCharacterCount,
            ("count", entry.Text!.Trim().Length));
    };
    return count;
  }
}
