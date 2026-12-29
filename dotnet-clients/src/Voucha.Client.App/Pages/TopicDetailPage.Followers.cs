using System.Diagnostics.CodeAnalysis;
using Voucha.Client.Core.Topics;

namespace Voucha.Client.App.Pages;

public partial class TopicDetailPage
{
  private Task LoadTopicAsidesAsync()
  {
    if (showSourceCrawls || sourceCrawlId is not null) return Task.CompletedTask;
    var previews = viewModel.LoadRelationPreviewsAsync();
    return isSourceDetail ? previews : Task.WhenAll(previews, viewModel.LoadFollowersAsync(sessionStore.Current.Identity?.Id));
  }

  [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "MAUI event handlers must not throw.")]
  private async void OnTopicPreviewClicked(object? sender, EventArgs e)
  {
    if (sender is not Button { CommandParameter: TopicPreviewLink link }) return;
    try
    {
      if (link.ExternalUri is { } uri) await Launcher.Default.OpenAsync(uri);
      else if (link.TargetPath is { } path && Shell.Current is AppShell shell)
        await shell.OpenNativePathAsync(path).ConfigureAwait(true);
    }
    catch (Exception ex)
    {
      System.Diagnostics.Debug.WriteLine(ex);
    }
  }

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
