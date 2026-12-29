using Microsoft.Maui.ApplicationModel;
using Voucha.Client.Core.Analytics;
using Voucha.Client.Core.Content;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.App.Pages;

/// <summary>Narrow, user-initiated player for backend-approved provider players and MP4 video.</summary>
public sealed partial class EmbedPlayerPage : ContentPage
{
  private readonly UrlEmbedPlayback playback;
  private readonly VerticalStackLayout playerLayout;

  private readonly Func<PlaybackObservation?>? observePlay;
  private PlaybackObservation? observation;

  internal void StartObservingVideo()
  {
    observation?.Cancel();
    observation = playback.IsDirectVideo ? observePlay?.Invoke() : null;
  }

  internal void VideoStateChanged(string state) => observation?.StateChanged(state);

  public EmbedPlayerPage(UrlEmbedPlayback playback, Action<Uri>? recordSource = null, ILauncher? launcher = null,
      Func<PlaybackObservation?>? observePlay = null)
  {
    this.playback = playback ?? throw new ArgumentNullException(nameof(playback));
    this.observePlay = observePlay;
    Title = UiCopy.Localize(UiMessageKey.NativeDotnetMediaPlaybackPlay);
    var open = UiCopy.Bind(new Button(), Button.TextProperty, UiMessageKey.NativeSwiftPodcastPlaybackOpenSource);
    open.Clicked += async (_, _) =>
    {
      recordSource?.Invoke(playback.SourceUrl);
      await (launcher ?? Launcher.Default).OpenAsync(playback.SourceUrl).ConfigureAwait(true);
    };
    playerLayout = new VerticalStackLayout { Padding = 20, Spacing = 8, Children = { open } };
    Content = playerLayout;
  }
}
