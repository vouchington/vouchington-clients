using Voucha.Client.Core.Analytics;
using Voucha.Client.Core.NewsFeeds;

namespace Voucha.Client.App.Pages;

public partial class NewsFeedsPage
{
  private async void OnEmbedPlayClicked(object? sender, EventArgs args)
  {
    if (sender is Button { CommandParameter: NewsFeedItem { EmbedPreview.Playback: { } playback } item })
    {
      Action<Uri>? recordSource = item.HasItemActions
          ? url => serviceProvider.RecordReaderClick(ReaderClick.Article(item.Id), url)
          : null;
      await Navigation.PushAsync(new EmbedPlayerPage(playback, recordSource,
          observePlay: item.HasItemActions ? serviceProvider.ObservePlay("rss_feed_item", item.Id) : null)).ConfigureAwait(true);
    }
  }

  private async void OnEmbedOpenClicked(object? sender, EventArgs args)
  {
    if (sender is Button { CommandParameter: NewsFeedItem { EmbedPreview.SourceUrl: { } sourceUrl } item })
    {
      if (item.HasItemActions) serviceProvider.RecordReaderClick(ReaderClick.Article(item.Id), sourceUrl);
      await viewModel.OpenSourceAsync(item, sessionStore, () => Launcher.Default.OpenAsync(sourceUrl)).ConfigureAwait(true);
    }
  }
}
