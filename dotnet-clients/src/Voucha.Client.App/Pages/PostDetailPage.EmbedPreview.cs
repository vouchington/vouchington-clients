using Voucha.Client.Core.Analytics;

namespace Voucha.Client.App.Pages;

public partial class PostDetailPage
{
  private async void OnEmbedPlayClicked(object? sender, EventArgs args)
  {
    if (sender is Button { CommandParameter: PostDetailPageRow { VisibleEmbedPreview.Playback: { } playback } item })
      await Navigation.PushAsync(new EmbedPlayerPage(playback, observePlay: serviceProvider.ObservePlay("post", item.Id))).ConfigureAwait(true);
  }

  private async void OnEmbedOpenClicked(object? sender, EventArgs args)
  {
    if (sender is Button { CommandParameter: PostDetailPageRow { VisibleEmbedPreview.SourceUrl: { } sourceUrl } item })
    {
      serviceProvider.RecordReaderClick(ReaderClick.PostSource(item.Id, item.VisibleEmbedPreview?.ArticleItemId), sourceUrl);
      await Launcher.Default.OpenAsync(sourceUrl).ConfigureAwait(true);
    }
  }
}
