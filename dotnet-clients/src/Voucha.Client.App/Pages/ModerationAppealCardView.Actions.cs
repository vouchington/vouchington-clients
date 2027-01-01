using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Api;

namespace Voucha.Client.App.Pages;

internal sealed partial class ModerationAppealCardView
{
  private readonly Button refreshApproval = UiCopy.Bind(
      new Button { AutomationId = "appeal-refresh-approval" },
      Button.TextProperty,
      UiMessageKey.NativeDotnetCommonRefresh);

  private void ConfigureActions()
  {
    Children.Add(refreshApproval);
    refreshApproval.Clicked += async (_, _) => await WithAppeal((appeal, token) =>
        viewModel.RefreshApprovalAsync(appeal.Id, token)).ConfigureAwait(true);
    save.Clicked += async (_, _) => await WithAppeal(async (appeal, token) =>
    {
      _ = await viewModel.SaveDraftAsync(appeal, token).ConfigureAwait(true);
    }).ConfigureAwait(true);
    approve.Clicked += async (_, _) => await WithAppeal(viewModel.ApproveAsync).ConfigureAwait(true);
    deliver.Clicked += async (_, _) => await WithAppeal(viewModel.DeliverAsync).ConfigureAwait(true);
    rerun.Clicked += async (_, _) => await WithAppeal(viewModel.RerunAsync).ConfigureAwait(true);
    refreshAIRerun.Clicked += async (_, _) => await WithAppeal(viewModel.RefreshPendingAIRerunAsync).ConfigureAwait(true);
    accept.Clicked += async (_, _) => await ResolveAsync(ModerationAppealAction.Accept).ConfigureAwait(true);
    reduce.Clicked += async (_, _) => await ResolveAsync(ModerationAppealAction.Reduce).ConfigureAwait(true);
    deny.Clicked += async (_, _) => await ResolveAsync(ModerationAppealAction.Deny).ConfigureAwait(true);
    refreshDelivery.Clicked += async (_, _) => await WithAppeal(viewModel.RefreshDeliveryStatusAsync).ConfigureAwait(true);
  }

  private void UpdateActions()
  {
    if (Appeal is not { } appeal) return;
    publicResponse.IsEnabled = viewModel.CanEdit(appeal);
    save.IsEnabled = viewModel.CanEdit(appeal);
    refreshApproval.IsVisible = viewModel.NeedsApprovalRefresh(appeal.Id);
    refreshApproval.IsEnabled = !viewModel.IsMutating;
    approve.IsEnabled = viewModel.CanApprove(appeal);
    deliver.IsEnabled = viewModel.CanDeliver(appeal);
    rerun.IsEnabled = viewModel.CanRerun(appeal);
    refreshAIRerun.IsVisible = viewModel.IsAIRerunPending(appeal);
    refreshAIRerun.IsEnabled = viewModel.CanRefreshAIRerun(appeal);
    aiRerunPending.IsVisible = refreshAIRerun.IsVisible;
    accept.IsEnabled = viewModel.CanResolve(appeal, ModerationAppealAction.Accept);
    reduce.IsEnabled = viewModel.CanResolve(appeal, ModerationAppealAction.Reduce);
    deny.IsEnabled = viewModel.CanResolve(appeal, ModerationAppealAction.Deny);
    refreshDelivery.IsVisible = viewModel.IsDeliveryAmbiguous(appeal);
  }

  private Task WithAppeal(Func<ModerationAppeal, CancellationToken, Task> action) =>
      Appeal is { } appeal
          ? RunLifecycleActionAsync(token => action(appeal, token))
          : Task.CompletedTask;

  private Task ResolveAsync(ModerationAppealAction action) =>
      Appeal is { } appeal
          ? RunLifecycleActionAsync(token => viewModel.ResolveAsync(appeal, action, token))
          : Task.CompletedTask;

  private async Task RunLifecycleActionAsync(Func<CancellationToken, Task> action)
  {
    var token = lifecycleToken();
    try
    {
      await action(token).ConfigureAwait(true);
    }
    catch (OperationCanceledException) when (token.IsCancellationRequested)
    {
    }
  }
}
