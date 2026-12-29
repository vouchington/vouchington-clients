using Voucha.Client.Core.Analytics;
using Voucha.Client.Core.Posts;

namespace Voucha.Client.App.Pages;

public partial class PostsPage
{
  private async void OnEmbedPlayClicked(object? sender, EventArgs args)
  {
    if (sender is Button { CommandParameter: PostRow { VisibleEmbedPreview.Playback: { } playback } item })
      await Navigation.PushAsync(new EmbedPlayerPage(playback, observePlay: serviceProvider.ObservePlay("post", item.Id))).ConfigureAwait(true);
  }

  private async void OnEmbedOpenClicked(object? sender, EventArgs args)
  {
    if (sender is Button { CommandParameter: PostRow { VisibleEmbedPreview.SourceUrl: { } sourceUrl } item })
    {
      serviceProvider.RecordReaderClick(ReaderClick.PostSource(item.Id, item.VisibleEmbedPreview?.ArticleItemId), sourceUrl);
      await Launcher.Default.OpenAsync(sourceUrl).ConfigureAwait(true);
    }
  }
}
