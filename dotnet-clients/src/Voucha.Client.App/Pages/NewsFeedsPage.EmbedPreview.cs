using Voucha.Client.Core.Analytics;
using Voucha.Client.Core.NewsFeeds;

namespace Voucha.Client.App.Pages;

public partial class NewsFeedsPage
{
  private async void OnEmbedPlayClicked(object? sender, EventArgs args)
  {
    if (sender is Button { CommandParameter: NewsFeedItem { EmbedPreview.Playback: { } playback } })
      await Navigation.PushAsync(new EmbedPlayerPage(playback)).ConfigureAwait(true);
  }

  private async void OnEmbedOpenClicked(object? sender, EventArgs args)
  {
    if (sender is Button { CommandParameter: NewsFeedItem { EmbedPreview.SourceUrl: { } sourceUrl } item })
    {
      serviceProvider.RecordReaderClick(ReaderClick.Article(item.Id), sourceUrl);
      await Launcher.Default.OpenAsync(sourceUrl).ConfigureAwait(true);
    }
  }
}
