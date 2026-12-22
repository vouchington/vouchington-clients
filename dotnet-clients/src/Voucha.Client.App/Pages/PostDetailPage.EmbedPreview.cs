namespace Voucha.Client.App.Pages;

public partial class PostDetailPage
{
  private async void OnEmbedPlayClicked(object? sender, EventArgs args)
  {
    if (sender is Button { CommandParameter: PostDetailPageRow { VisibleEmbedPreview.Playback: { } playback } })
      await Navigation.PushAsync(new EmbedPlayerPage(playback)).ConfigureAwait(true);
  }

  private async void OnEmbedOpenClicked(object? sender, EventArgs args)
  {
    if (sender is Button { CommandParameter: PostDetailPageRow { VisibleEmbedPreview.SourceUrl: { } sourceUrl } })
      await Launcher.Default.OpenAsync(sourceUrl).ConfigureAwait(true);
  }
}
