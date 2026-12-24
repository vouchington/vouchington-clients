using System.Diagnostics.CodeAnalysis;

namespace Voucha.Client.App.Pages;

public partial class TopicDetailPage
{
  // Topic pages only: source and crawl-history routes reuse this page for other content.
  private Task LoadFollowersAsync() => isSourceDetail || showSourceCrawls || sourceCrawlId is not null
      ? Task.CompletedTask
      : viewModel.LoadFollowersAsync(sessionStore.Current.Identity?.Id);

  [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "MAUI event handlers must not throw.")]
  private async void OnContinueTopicFollowersClicked(object? sender, EventArgs e)
  {
    try
    {
      await viewModel.Followers.ContinueAsync().ConfigureAwait(true);
    }
    catch (Exception ex)
    {
      System.Diagnostics.Debug.WriteLine(ex);
    }
  }

  [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "MAUI event handlers must not throw.")]
  private async void OnTopicFollowerClicked(object? sender, EventArgs e)
  {
    if (sender is not Button { CommandParameter: string targetPath } || Shell.Current is not AppShell shell) return;
    try
    {
      await shell.OpenNativePathAsync(targetPath).ConfigureAwait(true);
    }
    catch (Exception ex)
    {
      System.Diagnostics.Debug.WriteLine(ex);
    }
  }

  [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "MAUI event handlers must not throw.")]
  private async void OnShowExperiencesClicked(object? sender, EventArgs e)
  {
    if (Shell.Current is not AppShell shell) return;
    var type = isSourceDetail ? "source" : "topic";
    try
    {
      await shell.OpenNativePathAsync($"/{type}/{topicIdOrSlug}/experiences").ConfigureAwait(true);
    }
    catch (Exception ex)
    {
      System.Diagnostics.Debug.WriteLine(ex);
    }
  }
}
