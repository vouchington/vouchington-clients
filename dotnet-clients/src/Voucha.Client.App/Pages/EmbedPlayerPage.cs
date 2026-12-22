using CommunityToolkit.Maui.Views;
using Microsoft.Maui.ApplicationModel;
using Voucha.Client.App.Controls;
using Voucha.Client.Core.Content;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.App.Pages;

/// <summary>Narrow, user-initiated player for backend-approved provider players and MP4 video.</summary>
public sealed class EmbedPlayerPage : ContentPage
{
  private readonly UrlEmbedPlayback playback;
  private readonly VerticalStackLayout playerLayout;
  private ProviderEmbedWebView? player;
  private MediaElement? video;
  private bool failed;

  public EmbedPlayerPage(UrlEmbedPlayback playback)
  {
    this.playback = playback ?? throw new ArgumentNullException(nameof(playback));
    Title = UiCopy.Localize(UiMessageKey.NativeDotnetMediaPlaybackPlay);
    var open = UiCopy.Bind(new Button(), Button.TextProperty, UiMessageKey.NativeSwiftPodcastPlaybackOpenSource);
    open.Clicked += async (_, _) => await Launcher.Default.OpenAsync(playback.SourceUrl).ConfigureAwait(true);
    playerLayout = new VerticalStackLayout { Padding = 20, Spacing = 8, Children = { open } };
    Content = playerLayout;
  }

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
    video.MediaFailed += OnVideoFailed;
    playerLayout.Insert(0, video);
    video.Source = MediaSource.FromUri(playback.MediaUrl);
  }

  private void OnVideoFailed(object? sender, EventArgs args) => Dispatcher.Dispatch(() =>
  {
    failed = true;
    playback.Fail();
    RemoveVideo();
  });

  private void RemoveVideo()
  {
    if (video is not { } active) return;
    video = null;
    active.MediaFailed -= OnVideoFailed;
    active.Stop();
    active.Source = null;
    active.Handler?.DisconnectHandler();
    playerLayout.Remove(active);
    // Setting Source restarts MediaElement's 200 ms status timer; only Dispose stops it.
    active.Dispose();
  }
}
