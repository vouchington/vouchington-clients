using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.App.Pages;

public partial class PostDetailPage
{
  private async void OnDeleteClicked(object? sender, EventArgs e)
  {
    if (!await EnsureSignedInAsync()) return;
    var row = RowFrom(sender);
    var owner = sessionStore.Current;
    var model = binding.ViewModel;
    var expectedRemoved = row.Post.RemovedFromCommunity == true;
    var confirm = await DisplayAlertAsync(
        UiCopy.Localize(UiMessageKey.NativeDotnetCsharpDialogsDeletePost),
        UiCopy.Localize(expectedRemoved ? UiMessageKey.SharedPostDeletionRemoved : UiMessageKey.NativeDotnetCsharpThisCannotBeUndone),
        UiCopy.Localize(UiMessageKey.NativeDotnetCsharpDelete),
        UiCopy.Localize(UiMessageKey.NativeDotnetCsharpCancel));
    if (!confirm) return;
    await RunMutationAsync(async () =>
    {
      if (sessionStore.Current != owner || model != binding.ViewModel) return;
      PostDeletionOutcome? outcome;
      try
      {
        outcome = await model.DeleteAsync(row.Id, expectedRemoved);
      }
      finally
      {
        if (sessionStore.Current == owner && model == binding.ViewModel) binding.RefreshRows();
      }
      if (sessionStore.Current != owner || model != binding.ViewModel) return;
      if (outcome == PostDeletionOutcome.RemovedFromCommunity)
      {
        var key = model.WasRemoved(row.Id) && !model.IsRootReadOnly && model.RootPost?.CanDelete == true
            ? UiMessageKey.SharedPostDeletionRemoved
            : UiMessageKey.SharedPostDeletionWebsite;
        await DisplayAlertAsync(UiCopy.Localize(UiMessageKey.NativeDotnetCsharpDialogsDeletePost),
            UiCopy.Localize(key), UiCopy.Localize(UiMessageKey.NativeDotnetCsharpOk));
      }
    });
  }
}
