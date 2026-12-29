using CommunityToolkit.Maui.Views;
using Voucha.Client.App.Controls;

namespace Voucha.Client.App.Pages;

public sealed partial class EmbedPlayerPage
{
  private ProviderEmbedWebView? player;
  private MediaElement? video;
  private bool failed;

  protected override void OnAppearing()
  {
    base.OnAppearing();
    if (failed) return;
    if (playback.IsDirectVideo)
    {
      ShowVideo();
      return;
    }

    if (player is null)
    {
      player = new ProviderEmbedWebView();
      playerLayout.Insert(0, player);
    }
    player.Load(playback.MediaUrl);
  }

  protected override void OnDisappearing()
  {
    if (player is { } active)
    {
      player = null;
      active.Unload();
      playerLayout.Remove(active);
    }
    RemoveVideo();
    base.OnDisappearing();
  }

  private void ShowVideo()
  {
    if (video is not null) return;
    video = new MediaElement { HeightRequest = 240, ShouldAutoPlay = true, ShouldShowPlaybackControls = true };
    StartObservingVideo();
    video.StateChanged += OnVideoStateChanged;
    video.MediaFailed += OnVideoFailed;
    playerLayout.Insert(0, video);
    video.Source = MediaSource.FromUri(playback.MediaUrl);
  }

  private void OnVideoStateChanged(object? sender, EventArgs args)
  {
    if (video is { } active && ReferenceEquals(sender, active)) VideoStateChanged(active.CurrentState.ToString());
  }

  private void OnVideoFailed(object? sender, EventArgs args) => Dispatcher.Dispatch(() =>
  {
    if (!ReferenceEquals(sender, video)) return;
    failed = true;
    playback.Fail();
    RemoveVideo();
  });

  private void RemoveVideo()
  {
    if (video is not { } active) return;
    video = null;
    observation?.Cancel();
    active.StateChanged -= OnVideoStateChanged;
    active.MediaFailed -= OnVideoFailed;
    active.Stop();
    active.Source = null;
    active.Handler?.DisconnectHandler();
    playerLayout.Remove(active);
    // Setting Source restarts MediaElement's 200 ms status timer; only Dispose stops it.
    active.Dispose();
  }
}
