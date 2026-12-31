using System.Diagnostics.CodeAnalysis;
using Voucha.Client.Core.Topics;

namespace Voucha.Client.App.Pages;

public partial class TopicDetailPage
{
  private async void OnLoadMoreParents(object? sender, EventArgs args) =>
      await viewModel.Parents.ContinueAsync().ConfigureAwait(true);

  private async void OnLoadMoreChildren(object? sender, EventArgs args) =>
      await viewModel.Children.ContinueAsync().ConfigureAwait(true);

  [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "MAUI navigation handlers must not throw.")]
  private async void OnHierarchyTopicClicked(object? sender, EventArgs args)
  {
    if (sender is not Button { CommandParameter: TopicHierarchyLink link } || Shell.Current is not AppShell shell) return;
    try
    {
      await shell.OpenNativePathAsync(link.Target).ConfigureAwait(true);
    }
    catch (Exception ex)
    {
      System.Diagnostics.Debug.WriteLine(ex);
    }
  }
}
